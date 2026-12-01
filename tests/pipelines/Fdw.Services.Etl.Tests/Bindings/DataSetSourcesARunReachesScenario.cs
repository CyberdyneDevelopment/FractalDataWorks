using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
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

    public IGenericResult? Answer { get; set; }

    /// <summary>Gets the data sets the scenario states, by name, so a later step can add to one (FDW-8269).</summary>
    public Dictionary<string, IDataSetImplementationConfiguration> DataSetsByName { get; } = new(StringComparer.OrdinalIgnoreCase);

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
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(dataSet));
    }

    /// <summary>Starts a run of the pipeline "Landing" that reaches what <paramref name="reach"/> states, acting with one role, and keeps the answer.</summary>
    /// <param name="reach">What the pipeline reads and writes.</param>
    /// <returns>A task that completes when the start has answered.</returns>
    public async Task Start(PipelineReach reach)
    {
        var authority = new PipelineRunAuthority(
            Grants.Object, DataSets.Object, Connections.Object, DataStores.Object, Judgment.Object, Nesting.Object);
        Answer = await authority.Authorize(Caller(), reach, [Role], NullLogger.Instance, TestContext.Current.CancellationToken);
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
        nesting.Setup(n => n.Check(It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>())).ReturnsAsync(GenericResult.Success());
        return nesting;
    }
}
