using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Descriptions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7096: a schema read, refresh, container discovery or discovery into a store whose read of the connection's configuration was cancelled comes
/// back as that cancel, not as ConnectionConfigNotFound (FDW-7031). The connection configuration provider is the real one, over a gateway that
/// answers the cancel, so the cancel reaches the service as it would from the store; nothing else is asked.
/// </summary>
public sealed class SchemaInformationServiceCancelTests
{
    private static readonly DataStoreDiscoveryOptions Options = new()
    {
        ExcludedSchemas = ["sys"],
        DiscoverViews = false,
        DiscoverIndexes = false,
        DiscoverForeignKeys = false,
        DiscoverDescriptions = false,
    };

    private readonly CancellingConfigurationGateway _gateway = new();

    private SchemaInformationService Service() =>
        new(
            new Mock<IConnectionProvider>(MockBehavior.Strict).Object,
            new ConnectionConfigurationProvider(
                NullLogger<ConnectionConfigurationProvider>.Instance, CancellingConfigurationGateway.Provider(_gateway), "PlatformConfiguration", "conn", "Connection", new Lazy<IConfigurationPlacement>(() => new UnavailablePlacement()),
                // The cancelled connection read answers before any description is read or written.
                new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, new UnavailableAppLinks(),
                new Lazy<IConnectionPurposeGate>(() => new Mock<IConnectionPurposeGate>(MockBehavior.Strict).Object)),
            new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict).Object,
            new Mock<IDataStoreWrites>(MockBehavior.Strict).Object,
            NullLogger<SchemaInformationService>.Instance);

    [Fact]
    public async Task GetSchemaPassesUpACancelledConfigurationRead()
    {
        Cancels.ShouldBeTheCancel((await Service().GetSchema("Main", Options, TestContext.Current.CancellationToken)).WithoutValue());
        _gateway.Calls.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task RefreshSchemaPassesUpACancelledConfigurationRead() =>
        Cancels.ShouldBeTheCancel((await Service().RefreshSchema("Main", Options, TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task DiscoverContainersPassesUpACancelledConfigurationRead() =>
        Cancels.ShouldBeTheCancel((await Service().DiscoverContainers("Main", Options, TestContext.Current.CancellationToken)).WithoutValue());

    [Fact]
    public async Task DiscoverIntoPassesUpACancelledConfigurationRead()
    {
        var store = new DataStoreImplementationConfiguration { Id = Guid.NewGuid(), Name = "OpsDb", ConnectionId = Guid.NewGuid() };

        Cancels.ShouldBeTheCancel((await Service().DiscoverInto(store, Options, refresh: false, TestContext.Current.CancellationToken)).WithoutValue());
    }
}
