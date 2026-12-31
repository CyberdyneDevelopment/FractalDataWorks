using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// What one scenario of DataSetSourcesARunReaches.feature (FDW-8247), GraphDataSetsARunReaches.feature and PipelineContainersARunReaches.feature
/// (FDW-8269) holds: the caller's world as the start check reads it, the id of each connection by its name, and the start's answer.
/// </summary>
internal sealed class DataSetSourcesARunReachesScenario
{
    private const string Role = "DataEngineer";

    public Mock<IRoleGrants> Grants { get; } = new();

    public Mock<IDataSetConfigurationProvider> DataSets { get; } = new();

    public Mock<IConnectionConfigurationProvider> Connections { get; } = new();

    public Mock<IDataStoreProvider> DataStores { get; } = new();

    public Mock<IUnrecordedContainerJudgment> Judgment { get; } = new();

    /// <summary>Gets the nesting check (FDW-8269): it answers success unless a scenario states otherwise.</summary>
    public Mock<IDataSetNestingCheck> Nesting { get; } = NestingThatPasses();

    /// <summary>Gets the id of each connection the scenario states, by its name.</summary>
    public Dictionary<string, Guid> ConnectionIds { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the connection that serves each data store the scenario states, by the store's name.</summary>
    public Dictionary<string, Guid> StoreConnections { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the owners' judgment of the containers a run writes (FDW-8482): it admits them in these scenarios.</summary>
    public Mock<IDataStoreRunWrites> RunWrites { get; } = RunWritesThatAdmit();

    /// <summary>Gets the run contract a started child is handed to (FDW-8530): what it was handed, if the start was admitted.</summary>
    public Mock<IPipelineRuns> Runs { get; } = new();

    public Result? Answer { get; set; }

    /// <summary>Gets the data sets the scenario states, by name, so a later step can add to one (FDW-8269).</summary>
    public Dictionary<string, IDataSetImplementationConfiguration> DataSetsByName { get; } = new(StringComparer.OrdinalIgnoreCase);

    public DataSetSourcesARunReachesScenario()
    {
        // PipelineRunAuthority's record-only reads answer from the by-name/by-id setup the steps hold (FDW-10803).
        DataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((string name, int level, ConfigurationReadOptions options, CancellationToken ct) => DataSets.Object.Get(name, ct));
        Connections
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, int level, ConfigurationReadOptions options, CancellationToken ct) => Connections.Object.Get(id, ct));
    }

    /// <summary>Gets the id of the connection named <paramref name="name"/>, the same one each time the scenario asks.</summary>
    /// <param name="name">The connection's name.</param>
    /// <returns>Its id.</returns>
    public Guid IdOf(string name)
    {
        if (!ConnectionIds.TryGetValue(name, out var id))
        {
            id = Guid.CreateVersion7();
            ConnectionIds[name] = id;
        }

        return id;
    }

    /// <summary>Keeps a data set the scenario states and answers it to the caller's read by its name.</summary>
    /// <param name="dataSet">The data set, as the provider reads it whole.</param>
    public void Stored(IDataSetImplementationConfiguration dataSet)
    {
        DataSetsByName[dataSet.Name] = dataSet;
        DataSets.Setup(p => p.Get(dataSet.Name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(dataSet));
    }

    /// <summary>Starts a run of the pipeline "Landing" that reaches what <paramref name="reach"/> states, acting with one role, and keeps the answer.</summary>
    /// <param name="reach">What the pipeline reads and writes.</param>
    /// <returns>A task that completes when the start has answered.</returns>
    public async Task Start(PipelineReach reach)
    {
        Answer = await Authority().Authorize(Caller(), reach, [Role], NullLogger<PipelineRunAuthority>.Instance, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Starts the pipeline "Landing", which reads the data set <paramref name="dataSet"/>, as a run starts it (FDW-8530): through the real starter and the real judgment over the
    /// authority of the scenario, acting with one role, and keeps the answer.
    /// </summary>
    /// <param name="triggerSource">What starts it: a step's or an orchestration node's.</param>
    /// <param name="byId">Whether the pipeline is named by its id, as an orchestration node's members are, and not by its name.</param>
    /// <param name="dataSet">The data set the pipeline reads.</param>
    /// <returns>A task that completes when the start has answered.</returns>
    public async Task StartChild(string triggerSource, bool byId, string dataSet)
    {
        var graph = new GraphPipelineConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = "Landing",
            Components = [new PipelineComponentConfiguration { Name = "Source", ComponentType = "DataSetSource", DataSetName = dataSet }],
        };
        var pipelines = new Mock<IPipelineConfigurationProvider>();
        pipelines
            .Setup(p => p.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(graph));
        pipelines
            .Setup(p => p.Get(It.IsAny<Guid>(), ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(graph));
        Runs.Setup(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Guid.CreateVersion7()));
        var starter = new PipelineRunStarter(
            Runs.Object, pipelines.Object, NullLogger<PipelineRunStarter>.Instance, judgment: new PipelineRunStartJudgment(Authority()));

        Answer = (await starter.Start(
            new PipelineRunStart
            {
                ParentExecutionId = Guid.CreateVersion7(),
                PipelineId = byId ? graph.Id : null,
                PipelineName = byId ? null : graph.Name,
                TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                RunRoles = [Role],
                TriggerSource = triggerSource,
                Parameters = [],
                AwaitCompletion = false
            },
            TestContext.Current.CancellationToken)).WithoutValue();
    }

    private PipelineRunAuthority Authority() => new(
        Grants.Object, DataSets.Object, Connections.Object, DataStores.Object, Judgment.Object, Nesting.Object, RunWrites.Object, Mock.Of<ITenantProvider>(),
        new AuthenticationContextAccessor());

    private static Mock<IDataStoreRunWrites> RunWritesThatAdmit()
    {
        var writes = new Mock<IDataStoreRunWrites>();
        writes.Setup(w => w.Admit(
                It.IsAny<IAuthenticationContext>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<DataStoreRunTarget>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        return writes;
    }

    private static IAuthenticationContext Caller()
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        caller.SetupGet(c => c.Roles).Returns([Role]);
        caller.SetupGet(c => c.UserId).Returns("22222222-2222-2222-2222-222222222222");
        return caller.Object;
    }

    private static Mock<IDataSetNestingCheck> NestingThatPasses()
    {
        var nesting = new Mock<IDataSetNestingCheck>();
        nesting.Setup(n => n.Check(It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>())).ReturnsAsync(Result.Succeeded());
        return nesting;
    }
}
