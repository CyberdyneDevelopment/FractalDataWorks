using System.Globalization;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Operations;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Evaluations.Waits;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// The real runner of the evaluations of the run queue (FDW-9495), with the real Waits evaluator, over the Waits evaluations a scenario attaches. The links are read through a
/// gateway that answers each query from the scenario's links of the queried table, filtered by the query's own criteria; the entries and the judgments are kept in memory.
/// </summary>
internal sealed class RunQueueRunner
{
    private const string DataStore = "ConfigurationDb";

    private readonly List<(string Container, EvaluationLinkConfiguration Link)> _links = [];
    private readonly Dictionary<Guid, WaitsEvaluationConfiguration> _stored = [];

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

    /// <summary>Attaches a Waits evaluation whose one rule fires the policy when <c>waitingRuns</c> is at least the number.</summary>
    /// <param name="kind">The kind the evaluation is attached at: Pipeline, Schedule or Server.</param>
    /// <param name="subjectId">The Id it is attached to there.</param>
    /// <param name="tenantId">The tenant the evaluation belongs to.</param>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="policyId">The policy its rule fires.</param>
    /// <param name="atLeast">The count the rule fires at.</param>
    public void Attach(string kind, Guid subjectId, Guid tenantId, string name, Guid policyId, int atLeast)
    {
        var stored = new WaitsEvaluationConfiguration
        {
            Id = Guid.NewGuid(), Name = name, Domain = "Evaluation", Implementation = "Waits", IsEnabled = true, FiresOnEntry = true,
            Rules =
            [
                new EvaluationRuleConfiguration
                {
                    Id = Guid.NewGuid(), Ordinal = 1, PolicyId = policyId,
                    FilterGroups =
                    [
                        new EvaluationFilterGroupConfiguration
                        {
                            Id = Guid.NewGuid(), Operator = "All", Ordinal = 1,
                            Conditions =
                            [
                                new EvaluationFilterConditionConfiguration
                                {
                                    Id = Guid.NewGuid(), FieldName = WaitsEvaluator.WaitingRuns, Operator = "GreaterThanOrEqual",
                                    Value = atLeast.ToString(CultureInfo.InvariantCulture), DataType = "Int64", Ordinal = 1,
                                },
                            ],
                        },
                    ],
                },
            ],
        };
        _links.Add((EvaluationSubjectKinds.ByName(kind).ContainerName,
            new EvaluationLinkConfiguration { Id = Guid.NewGuid(), SubjectId = subjectId, EvaluationId = stored.Id, TenantId = tenantId }));
        _stored[stored.Id] = stored;
    }

    /// <summary>Builds the runner over the attached evaluations.</summary>
    /// <param name="policies">The policies the rules fire.</param>
    /// <returns>The evaluations of the run queue.</returns>
    public IEvaluations<RunQueue> Evaluations(IPolicies policies)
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
        var evaluators = new Mock<IEvaluationServiceProvider>();
        evaluators.Setup(p => p.Get(It.IsAny<IGenericConfiguration>(), It.IsAny<CancellationToken>()))
            .Returns((IGenericConfiguration configuration, CancellationToken _) => Task.FromResult(
                GenericResult<IEvaluatorService>.Success(new WaitsEvaluator((WaitsEvaluationConfiguration)configuration, NullLogger.Instance))));
        return new SubjectEvaluations<RunQueue>(
            new AttachedEvaluations(gateways.Object, evaluations.Object, DataStore), evaluators.Object, policies, new Entries(), new Judgments());
    }

    // Answers a query of a link table from the scenario's links of that table, filtered by the query's own criteria (SubjectId, IsCurrent, IsDeleted).
    private IGenericResult<IEnumerable<EvaluationLinkConfiguration>> Links(IDataCommand command, DataStoreTarget target)
    {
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
}
