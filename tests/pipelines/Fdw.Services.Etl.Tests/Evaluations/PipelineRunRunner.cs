using System.Globalization;
using Fdw.Abstractions;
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
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Evaluations.PipelineRuns;
using Fdw.Services.Etl.Execution;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// The real runner of the evaluations of a pipeline's runs (FDW-9496), over the PipelineRun evaluations a scenario attaches to one pipeline. Each evaluator is built by the
/// real <see cref="PipelineRunEvaluatorFactory"/>, so an evaluation it refuses is refused here as in a host, and what each built evaluator measured is kept. The links are
/// read through a gateway that answers each query from the scenario's links, filtered by the query's own criteria; the entries and the judgments are kept in memory, or
/// where a scenario states (FDW-9548: the real stores over one operational store).
/// </summary>
internal sealed class PipelineRunRunner
{
    private const string DataStore = "ConfigurationDb";

    private readonly List<EvaluationLinkConfiguration> _links = [];
    private readonly Dictionary<Guid, PipelineRunEvaluationConfiguration> _stored = [];
    private bool _unreadable;

    /// <summary>Gets each run the built evaluators measured, with the values they measured, in order.</summary>
    public List<(PipelineRun Subject, IReadOnlyDictionary<string, object?> Values)> Measured { get; } = [];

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

    // The real evaluator, keeping what each measure answered.
    private sealed class Measuring(PipelineRunEvaluator evaluator, List<(PipelineRun Subject, IReadOnlyDictionary<string, object?> Values)> measured) : IEvaluator<PipelineRun>
    {
        public string Id => evaluator.Id;

        public string ServiceType => evaluator.ServiceType;

        public bool IsAvailable => evaluator.IsAvailable;

        public async Task<IGenericResult<Measurement>> Measure(PipelineRun subject, CancellationToken cancellationToken = default)
        {
            var answered = await evaluator.Measure(subject, cancellationToken);
            if (answered.IsSuccess && answered.Value is { } measurement)
            {
                measured.Add((subject, measurement.Values));
            }

            return answered;
        }

        public Task<IGenericResult<T>> Execute<T>(IGenericCommand command, CancellationToken cancellationToken = default) => evaluator.Execute<T>(command, cancellationToken);

        public Task<IGenericResult> Execute(IGenericCommand command, CancellationToken cancellationToken = default) => evaluator.Execute(command, cancellationToken);
    }

    /// <summary>Attaches a PipelineRun evaluation that counts the outcomes given, with one rule that fires the policy at the failures in a row given.</summary>
    /// <param name="pipelineId">The pipeline it is attached to.</param>
    /// <param name="tenantId">The tenant the evaluation belongs to.</param>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="outcomes">The outcomes it counts, as stored; none when it states none.</param>
    /// <param name="policyId">The policy its rule fires.</param>
    /// <param name="atLeast">The failures in a row the rule fires at.</param>
    /// <param name="firesOnEntry">Whether the rule fires only when its criteria start to hold.</param>
    /// <returns>The Id of the evaluation.</returns>
    public Guid Attach(Guid pipelineId, Guid tenantId, string name, IReadOnlyList<string> outcomes, Guid policyId, int atLeast, bool firesOnEntry) =>
        Attach(
            pipelineId, tenantId, name, outcomes, true, firesOnEntry,
            [new PipelineRunRule(PipelineRunEvaluator.ConsecutiveFailures, "GreaterThanOrEqual", atLeast.ToString(CultureInfo.InvariantCulture), "Int64", policyId)]);

    /// <summary>Attaches a PipelineRun evaluation with the rules given, each judged in the order given (FDW-9589).</summary>
    /// <param name="pipelineId">The pipeline it is attached to.</param>
    /// <param name="tenantId">The tenant the evaluation belongs to.</param>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="outcomes">The outcomes it counts, as stored.</param>
    /// <param name="isEnabled">Whether the evaluation is switched on.</param>
    /// <param name="firesOnEntry">Whether its rules fire only when their criteria start to hold.</param>
    /// <param name="rules">Its rules, in the order they are judged.</param>
    /// <returns>The Id of the evaluation.</returns>
    public Guid Attach(
        Guid pipelineId, Guid tenantId, string name, IReadOnlyList<string> outcomes, bool isEnabled, bool firesOnEntry, IReadOnlyList<PipelineRunRule> rules)
    {
        var stored = new PipelineRunEvaluationConfiguration
        {
            Id = Guid.NewGuid(), Name = name, Domain = "Evaluation", Implementation = "PipelineRun", IsEnabled = isEnabled, FiresOnEntry = firesOnEntry,
            Outcomes = [.. outcomes.Select(outcome => new PipelineRunEvaluationOutcomeConfiguration { Id = Guid.NewGuid(), Outcome = outcome })],
            Rules =
            [
                .. rules.Select((rule, index) => new EvaluationRuleConfiguration
                {
                    Id = Guid.NewGuid(), Ordinal = index + 1, PolicyId = rule.PolicyId,
                    FilterGroups =
                    [
                        new EvaluationFilterGroupConfiguration
                        {
                            Id = Guid.NewGuid(), Operator = "All", Ordinal = 1,
                            Conditions =
                            [
                                new EvaluationFilterConditionConfiguration
                                {
                                    Id = Guid.NewGuid(), FieldName = rule.Field, Operator = rule.Comparison, Value = rule.Value, DataType = rule.DataType, Ordinal = 1,
                                },
                            ],
                        },
                    ],
                }),
            ],
        };
        _links.Add(new EvaluationLinkConfiguration { Id = Guid.NewGuid(), SubjectId = pipelineId, EvaluationId = stored.Id, TenantId = tenantId });
        _stored[stored.Id] = stored;
        return stored.Id;
    }

    /// <summary>Makes the links of the pipeline's evaluations unreadable: the gateway answers every query with a failure.</summary>
    public void CannotBeRead() => _unreadable = true;

    /// <summary>Builds the runner over the attached evaluations.</summary>
    /// <param name="policies">The policies the rules fire.</param>
    /// <param name="pipelines">The pipelines each evaluator reads.</param>
    /// <param name="history">The run history each evaluator counts.</param>
    /// <returns>The evaluations of a pipeline's runs.</returns>
    public IEvaluations<PipelineRun> Evaluations(IPolicies policies, IPipelineFailureConfigurations pipelines, IPipelineRunHistory history) =>
        Evaluations(policies, pipelines, history, new Entries(), new Judgments());

    /// <summary>Builds the runner of one host over the attached evaluations, keeping its entries and judgments where the host states (FDW-9548).</summary>
    /// <param name="policies">The policies the rules fire.</param>
    /// <param name="pipelines">The pipelines each evaluator reads.</param>
    /// <param name="history">The run history each evaluator counts.</param>
    /// <param name="entries">Where the host keeps the entries of the rules that fire on entry.</param>
    /// <param name="judgments">Where the host keeps its judgments.</param>
    /// <returns>The evaluations of a pipeline's runs.</returns>
    public IEvaluations<PipelineRun> Evaluations(
        IPolicies policies, IPipelineFailureConfigurations pipelines, IPipelineRunHistory history, IEvaluationEntries entries, IEvaluationJudgments judgments)
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<EvaluationLinkConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken _) => Task.FromResult(Links(command, target)));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(DataStore)).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var evaluations = new Mock<IEvaluationConfigurationProvider>();
        evaluations.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, int _, ConfigurationReadOptions _, CancellationToken _) =>
                Task.FromResult(GenericResult<IEvaluationImplementationConfiguration>.Success(_stored[id])));
        var factory = new PipelineRunEvaluatorFactory(NullLogger<PipelineRunEvaluatorFactory>.Instance, pipelines, history);
        var evaluators = new Mock<IEvaluationServiceProvider>();
        evaluators.Setup(p => p.Get(It.IsAny<IGenericConfiguration>(), It.IsAny<CancellationToken>()))
            .Returns((IGenericConfiguration configuration, CancellationToken _) => Task.FromResult(Built(factory.Create((PipelineRunEvaluationConfiguration)configuration))));
        return new SubjectEvaluations<PipelineRun>(
            new AttachedEvaluations(gateways.Object, evaluations.Object, DataStore), evaluators.Object, policies, entries, judgments);
    }

    private IGenericResult<IEvaluatorService> Built(IGenericResult<PipelineRunEvaluator> created) =>
        created.IsSuccess && created.Value is { } evaluator
            ? GenericResult<IEvaluatorService>.Success(new Measuring(evaluator, Measured))
            : created.ToNewResult<IEvaluatorService>();

    // Answers a query of the pipeline's link table from the scenario's links, filtered by the query's own criteria (SubjectId, IsCurrent, IsDeleted).
    private IGenericResult<IEnumerable<EvaluationLinkConfiguration>> Links(IDataCommand command, DataStoreTarget target)
    {
        if (_unreadable)
        {
            return GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Failure(new GenericMessage("the links of the pipeline's evaluations could not be read"));
        }

        Assert.Equal(EvaluationSubjectKinds.ByName("Pipeline").ContainerName, target.Container);
        var filter = Assert.IsType<QueryCommand<EvaluationLinkConfiguration>>(command).Filter?.Root;
        Assert.NotNull(filter);
        return GenericResult<IEnumerable<EvaluationLinkConfiguration>>.Success(
        [
            .. _links.Where(link => InMemoryQuery.Matches(
                    new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["SubjectId"] = link.SubjectId, ["IsCurrent"] = link.IsCurrent, ["IsDeleted"] = link.IsDeleted,
                    },
                    filter,
                    NullLogger.Instance).Value),
        ]);
    }
}
