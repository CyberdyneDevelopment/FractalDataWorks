using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Evaluations.ScheduleFails;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Evaluations.Waits;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Scheduling.Tests.Scenarios;

/// <summary>
/// The steps of ScheduleFailures.feature (FDW-6144, FDW-9493, FDW-9494): the real reporter, the real runner of <see cref="IEvaluations{TSubject}"/> and the real evaluator
/// of ScheduleFails and ServerScheduleFails, over the evaluations a scenario attaches. The links are read through a gateway that answers each query from the scenario's
/// links, filtered by the query's own criteria; the rule's PauseSchedule policy acts through a pauser that remembers what it paused.
/// </summary>
[Binding]
internal sealed class ScheduleFailureSteps
{
    private const string DataStore = "ConfigurationDb";
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid PausePolicyId = Guid.Parse("99999999-9999-4999-8999-999999999999");
    private static readonly DateTimeOffset Fired = new(2026, 12, 7, 2, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<string, Guid> Schedules = new(StringComparer.Ordinal)
    {
        ["Nightly"] = Guid.Parse("22222222-2222-2222-2222-222222222222"),
        ["Hourly"] = Guid.Parse("33333333-3333-3333-3333-333333333333"),
    };

    private readonly List<(Guid Schedule, string Kind, string Reason)> _paused = [];
    private readonly List<IGenericResult> _reports = [];
    private readonly List<(string Container, EvaluationLinkConfiguration Link)> _links = [];
    private readonly Dictionary<Guid, IEvaluationImplementationConfiguration> _stored = [];
    private readonly Dictionary<Guid, IEvaluatorService> _evaluators = [];
    private bool _linksFail;
    private ScheduleFailureReporter? _reporter;

    // The rule's policy: a PauseSchedule policy that pauses through the scenario's pauser, as the real type does through ISchedulePauser.
    private sealed class PausingPolicies(List<(Guid Schedule, string Kind, string Reason)> paused) : IPolicies
    {
        private static readonly IPolicyType PauseSchedule = PolicyTypes.ByName("PauseSchedule");

        public Task<IGenericResult> Act(Guid policyId, PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
        {
            paused.Add((firing.Subject.SubjectId, firing.Subject.Kind.Name, firing.Reason));
            return Task.FromResult(GenericResult.Success());
        }

        public Task<IGenericResult<Policy>> Get(Guid policyId, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<Policy>.Success(new Policy(policyId, "Pause the schedule", PauseSchedule, PauseSchedule.NewConfiguration())));

        public Task<IGenericResult<IReadOnlyList<PolicyHold>>> HoldsAt(IEvaluationSubjectKind subjectKind, Guid subjectId, Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<IReadOnlyList<PolicyHold>>.Success([]));

        public Task<IGenericResult> CheckRules(IEvaluationType type, string evaluationName, IReadOnlyList<Guid> rulePolicies, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult.Success());
    }

    // The open entries of rules that fire on entry, as ops.EvaluationEntry keeps them: one open entry per key.
    private sealed class Entries : IEvaluationEntries
    {
        private readonly HashSet<EvaluationEntryKey> _open = [];

        public Task<IGenericResult<bool>> Enter(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<bool>.Success(_open.Add(key)));

        public Task<IGenericResult> Leave(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default)
        {
            _open.Remove(key);
            return Task.FromResult(GenericResult.Success());
        }
    }

    private sealed class Judgments : IEvaluationJudgments
    {
        public Task<IGenericResult> Keep(EvaluationJudgment judgment, CancellationToken cancellationToken = default) => Task.FromResult(GenericResult.Success());
    }

    private ScheduleFailureReporter Reporter()
    {
        if (_reporter is { } built)
        {
            return built;
        }

        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<EvaluationLinkConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken _) => Task.FromResult(Links(command, target)));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(DataStore)).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var evaluations = new Mock<IEvaluationConfigurationProvider>();
        evaluations.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, int _, ConfigurationReadOptions _, CancellationToken _) => Task.FromResult(GenericResult<IEvaluationImplementationConfiguration>.Success(_stored[id])));
        var evaluators = new Mock<IEvaluationServiceProvider>();
        evaluators.Setup(p => p.Get(It.IsAny<IGenericConfiguration>(), It.IsAny<CancellationToken>()))
            .Returns((IGenericConfiguration configuration, CancellationToken _) =>
                Task.FromResult(GenericResult<IEvaluatorService>.Success(_evaluators[((IEvaluationImplementationConfiguration)configuration).Id])));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var attached = new AttachedEvaluations(gateways.Object, evaluations.Object, DataStore);
        var policies = new PausingPolicies(_paused);
        var entries = new Entries();
        var judgments = new Judgments();
        var services = new ServiceCollection();
        services.AddSingleton(accessor.Object);
        services.AddScoped<IEvaluations<ScheduleFireAttempt>>(_ => new SubjectEvaluations<ScheduleFireAttempt>(attached, evaluators.Object, policies, entries, judgments));
        var reporter = new ScheduleFailureReporter(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, NullLogger<ScheduleFailureReporter>.Instance);
        _reporter = reporter;
        return reporter;
    }

    // Answers a query of a link table from the scenario's links of that table, filtered by the query's own criteria (SubjectId, IsCurrent, IsDeleted).
    private IGenericResult<IEnumerable<EvaluationLinkConfiguration>> Links(IDataCommand command, DataStoreTarget target)
    {
        if (_linksFail)
        {
            return GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Failure(new GenericMessage("the evaluations are unreadable"));
        }

        var filter = Assert.IsType<QueryCommand<EvaluationLinkConfiguration>>(command).Filter?.Root;
        Assert.NotNull(filter);
        return GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Success(
        [
            .. _links.Where(link => string.Equals(link.Container, target.Container, StringComparison.Ordinal)
                    && InMemoryQuery.Matches(
                        new Dictionary<string, object?>(StringComparer.Ordinal)
                        {
                            ["SubjectId"] = link.Link.SubjectId, ["IsCurrent"] = link.Link.IsCurrent, ["IsDeleted"] = link.Link.IsDeleted,
                        },
                        filter,
                        NullLogger.Instance).Value)
                .Select(link => link.Link),
        ]);
    }

    private void Attach(string kind, Guid subjectId, IEvaluationImplementationConfiguration stored, IEvaluatorService? evaluator)
    {
        _links.Add((EvaluationSubjectKinds.ByName(kind).ContainerName,
            new EvaluationLinkConfiguration { Id = Guid.NewGuid(), SubjectId = subjectId, EvaluationId = stored.Id, TenantId = Tenant }));
        _stored[stored.Id] = stored;
        if (evaluator is not null)
        {
            _evaluators[stored.Id] = evaluator;
        }
    }

    // A rule that fires the pause when consecutiveFailures is at least the number.
    private static List<EvaluationRuleConfiguration> PauseAt(int atLeast) =>
    [
        new EvaluationRuleConfiguration
        {
            Id = Guid.NewGuid(), Ordinal = 1, PolicyId = PausePolicyId,
            FilterGroups =
            [
                new EvaluationFilterGroupConfiguration
                {
                    Id = Guid.NewGuid(), Operator = "All", Ordinal = 1,
                    Conditions =
                    [
                        new EvaluationFilterConditionConfiguration
                        {
                            Id = Guid.NewGuid(), FieldName = FailedFiresEvaluator<ScheduleFailsEvaluationConfiguration>.ConsecutiveFailures, Operator = "GreaterThanOrEqual",
                            Value = atLeast.ToString(System.Globalization.CultureInfo.InvariantCulture), DataType = "Int64", Ordinal = 1,
                        },
                    ],
                },
            ],
        },
    ];

    [Given("the tenant states the evaluation {string} that pauses a schedule at {int} failed fires in a row")]
    public void TheTenantStatesTheLimit(string name, int atLeast)
    {
        var stored = new ServerScheduleFailsEvaluationConfiguration
        {
            Id = Guid.NewGuid(), Name = name, Domain = "Evaluation", Implementation = "ServerScheduleFails", IsEnabled = true, FiresOnEntry = true, Rules = PauseAt(atLeast),
        };
        Attach("Server", Tenant, stored, new FailedFiresEvaluator<ServerScheduleFailsEvaluationConfiguration>(stored, NullLogger.Instance));
    }

    [Given("the schedule {string} states the evaluation {string} that pauses it at {int} failed fires in a row")]
    public void TheScheduleStatesTheLimit(string schedule, string name, int atLeast)
    {
        var stored = new ScheduleFailsEvaluationConfiguration
        {
            Id = Guid.NewGuid(), Name = name, Domain = "Evaluation", Implementation = "ScheduleFails", IsEnabled = true, FiresOnEntry = true, Rules = PauseAt(atLeast),
        };
        Attach("Schedule", Schedules[schedule], stored, new FailedFiresEvaluator<ScheduleFailsEvaluationConfiguration>(stored, NullLogger.Instance));
    }

    // A Waits evaluation (FDW-9495) judges the run queue, not a fire: the runner leaves it out of a fire's evaluations, so no evaluator of it is built.
    [Given("the tenant's only evaluation is {string}, which judges waiting runs")]
    public void TheTenantsOnlyEvaluationJudgesWaitingRuns(string name) =>
        Attach("Server", Tenant, new WaitsEvaluationConfiguration
        {
            Id = Guid.NewGuid(), Name = name, Domain = "Evaluation", Implementation = "Waits", IsEnabled = true, FiresOnEntry = true, Rules = PauseAt(1),
        }, null);

    [Given("the evaluations cannot be read")]
    public void TheEvaluationsCannotBeRead() => _linksFail = true;

    [When("these fires are reported:")]
    public async Task TheseFiresAreReported(Table table)
    {
        foreach (var row in table.Rows)
        {
            var failures = long.Parse(row["failures"], System.Globalization.CultureInfo.InvariantCulture);
            _reports.Add(await Reporter().Report(
                new ScheduleFireReport(Schedules[row["schedule"]], row["schedule"], Tenant, Fired, Fired, failures == 0, failures), TestContext.Current.CancellationToken));
        }
    }

    [When("a fire of {string} with {int} failures and no tenant is reported")]
    public async Task AFireWithNoTenantIsReported(string schedule, int failures) =>
        _reports.Add(await Reporter().Report(new ScheduleFireReport(Schedules[schedule], schedule, null, Fired, Fired, false, failures), TestContext.Current.CancellationToken));

    [Then("every report is taken")]
    public void EveryReportIsTaken() => Assert.All(_reports, report => Assert.True(report.IsSuccess, report.CurrentMessage));

    [Then("the schedules paused are {string}")]
    public void TheSchedulesPausedAre(string names)
    {
        var expected = names.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(name => Schedules[name]);
        Assert.Equal(expected, _paused.Select(paused => paused.Schedule));
        Assert.All(_paused, paused => Assert.Equal("Schedule", paused.Kind));
    }

    [Then("a pause of {string} says why: {string} and {string}")]
    public void APauseSaysWhy(string schedule, string evaluation, string values) =>
        Assert.Contains(_paused, paused => paused.Schedule == Schedules[schedule]
            && paused.Reason.Contains(evaluation, StringComparison.Ordinal) && paused.Reason.Contains(values, StringComparison.Ordinal));

    [Then("no schedule is paused")]
    public void NoScheduleIsPaused() => Assert.Empty(_paused);

    [Then("the report is refused with the code {string}")]
    public void TheReportIsRefused(string code)
    {
        var refused = Assert.Single(_reports);
        Assert.True(refused.IsFailure);
        Assert.Equal(code, refused.FirstFailureMessage()?.Code);
    }
}
