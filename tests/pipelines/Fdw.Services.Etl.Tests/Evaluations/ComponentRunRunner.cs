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
using Fdw.Services.Etl.Evaluations.ComponentIo;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// The real runner of the evaluations of a component's run (FDW-9496), with the real ComponentIo evaluator, over the ComponentIo evaluations a scenario attaches to one
/// component. The links are read through a gateway that answers each query from the scenario's links, filtered by the query's own criteria; the entries and the judgments
/// are kept in memory.
/// </summary>
internal sealed class ComponentRunRunner
{
    private const string DataStore = "ConfigurationDb";

    private readonly List<EvaluationLinkConfiguration> _links = [];
    private readonly Dictionary<Guid, ComponentIoEvaluationConfiguration> _stored = [];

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

    /// <summary>Attaches a ComponentIo evaluation whose one rule fires the policy when the component passed on fewer rows than the number.</summary>
    /// <param name="componentId">The component it is attached to.</param>
    /// <param name="tenantId">The tenant the evaluation belongs to.</param>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="policyId">The policy its rule fires.</param>
    /// <param name="fewerThan">The rows passed on that the rule fires below.</param>
    public void Attach(Guid componentId, Guid tenantId, string name, Guid policyId, int fewerThan)
    {
        var stored = new ComponentIoEvaluationConfiguration
        {
            Id = Guid.NewGuid(), Name = name, Domain = "Evaluation", Implementation = "ComponentIo", IsEnabled = true, FiresOnEntry = false,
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
                                    Id = Guid.NewGuid(), FieldName = ComponentIoEvaluator.RowsOut, Operator = "LessThan",
                                    Value = fewerThan.ToString(CultureInfo.InvariantCulture), DataType = "Int64", Ordinal = 1,
                                },
                            ],
                        },
                    ],
                },
            ],
        };
        _links.Add(new EvaluationLinkConfiguration { Id = Guid.NewGuid(), SubjectId = componentId, EvaluationId = stored.Id, TenantId = tenantId });
        _stored[stored.Id] = stored;
    }

    /// <summary>Builds the runner over the attached evaluations.</summary>
    /// <param name="policies">The policies the rules fire.</param>
    /// <returns>The evaluations of a component's run.</returns>
    public IEvaluations<ComponentRun> Evaluations(IPolicies policies)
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
                GenericResult<IEvaluatorService>.Success(new ComponentIoEvaluator((ComponentIoEvaluationConfiguration)configuration, NullLogger.Instance))));
        return new SubjectEvaluations<ComponentRun>(
            new AttachedEvaluations(gateways.Object, evaluations.Object, DataStore), evaluators.Object, policies, new Entries(), new Judgments());
    }

    // Answers a query of the component's link table from the scenario's links, filtered by the query's own criteria (SubjectId, IsCurrent, IsDeleted).
    private IGenericResult<IEnumerable<EvaluationLinkConfiguration>> Links(IDataCommand command, DataStoreTarget target)
    {
        Assert.Equal(EvaluationSubjectKinds.ByName("Component").ContainerName, target.Container);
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
