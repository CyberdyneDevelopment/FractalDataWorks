using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.EtlGateway;
using Microsoft.Extensions.Logging.Abstractions;
using static Fdw.Services.Etl.Tests.Graphs.GraphTestKit;

namespace Fdw.Services.Etl.Tests.Graphs;

/// <summary>Tests for who may save a graph that maintains a data store the host declares (FDW-10466).</summary>
public sealed class GraphHostStoreAccessTests
{
    private readonly Mock<IDataStoreProvider> _stores = new();

    public GraphHostStoreAccessTests()
    {
        Finds("Warehouse", declaredByHost: false);
        Finds("AuthDb", declaredByHost: true);
    }

    private void Finds(string store, bool declaredByHost) =>
        _stores.Setup(s => s.GetReference(store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreReference>.Success(new DataStoreReference(store, declaredByHost ? null : Guid.CreateVersion7(), declaredByHost)));

    private void Fails(string store, GenericMessage why) =>
        _stores.Setup(s => s.GetReference(store, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<DataStoreReference>.Failure(why));

    private Task<IGenericResult> Check(Guid tenant, params PipelineComponentConfiguration[] steps) =>
        new GraphHostStoreAccess(_stores.Object, new TenantRunAuthenticationContext(Guid.CreateVersion7(), "caller", tenant, [], []))
            .Check(Graph([.. steps], []), NullLogger.Instance, TestContext.Current.CancellationToken);

    private static PipelineComponentConfiguration Step(string name, string type, string? store) => new() { Name = name, ComponentType = type, DataStoreName = store };

    [Theory]
    [InlineData("PurgeRows")]
    [InlineData("RebuildIndexes")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantIsRefusedInTheWordsOfTheRunAndTheRefusalHasTheStep(string type)
    {
        var result = await Check(Guid.CreateVersion7(), Step("stored", type, "Warehouse"), Step("tidy", type, "AuthDb"));

        result.IsFailure.ShouldBeTrue();
        result.Code?.Name.ShouldBe("HostStoreMaintenanceNotPermitted");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("'tidy'");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(HostStoreMaintenance.Refusal("AuthDb"));
        result.CurrentMessage.ShouldNotBeNull().ShouldNotContain("'stored'");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheGlobalTenantSaves()
    {
        var result = await Check(AuthConstants.GlobalTenantId, Step("tidy", "PurgeRows", "AuthDb"));

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantSavesAStepOnAStoredStoreOnAMissingOneAndOnOneARunSupplies()
    {
        Fails("Gone", new GenericMessage(MessageSeverity.Error, "not there for this caller", "DATA-31100"));

        var result = await Check(
            Guid.CreateVersion7(), Step("a", "PurgeRows", "Warehouse"), Step("b", "PurgeRows", "Gone"), Step("c", "PurgeRows", null), Step("d", "ExecuteSql", "AuthDb"));

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreThatCannotBeReadRefusesTheSaveWithItsOwnFailure()
    {
        Fails("Warehouse", new GenericMessage(MessageSeverity.Error, "the lookup broke"));

        var result = await Check(Guid.CreateVersion7(), Step("tidy", "PurgeRows", "Warehouse"));

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("the lookup broke");
    }
}
