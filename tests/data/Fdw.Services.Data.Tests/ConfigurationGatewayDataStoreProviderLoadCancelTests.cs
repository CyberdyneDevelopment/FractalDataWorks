using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7096: a cancel answered while <see cref="ConfigurationGatewayDataStoreProvider.Load"/> reads the configured stores, or looks up the
/// configuration gateway whose own stores it merges in, comes back from Load as that cancel: not LoadFailed, and not a tree without those stores.
/// </summary>
public sealed class ConfigurationGatewayDataStoreProviderLoadCancelTests
{
    private static Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>> Stores(Result<IReadOnlyList<IDataStoreImplementationConfiguration>> all)
    {
        var stores = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>(MockBehavior.Strict);
        stores.Setup(s => s.Get(It.IsAny<CancellationToken>())).ReturnsAsync(all);
        return stores;
    }

    private static ConfigurationGatewayDataStoreProvider Provider(
        IDomainConfigurationProvider<IDataStoreImplementationConfiguration> stores, IConfigurationGatewayProvider? gateways = null) =>
        new(
            NullLogger<ConfigurationGatewayDataStoreProvider>.Instance,
            new ConfiguredDataStoreProvider(
                NullLogger<ConfiguredDataStoreProvider>.Instance, stores, new Mock<IDataStoreBuilderSelector>(MockBehavior.Strict).Object),
            stores,
            gateways);

    [Fact]
    public async Task ACancelledReadOfTheConfiguredStoresPassesTheCancelUp() =>
        Cancels.ShouldBeTheCancel(
            (await Provider(Stores(Cancels.Of<IReadOnlyList<IDataStoreImplementationConfiguration>>()).Object).Load(TestContext.Current.CancellationToken)).WithoutValue());

    // Why the gateway lookup can answer a cancel: the lookup is a result-returning contract, and FDW-7031 made MergeConfigurationGatewayDataStores pass
    // its non-success up whole. Load reads that answer by IsFailure, so a cancel there would come back as a success without the gateway's stores.
    [Fact]
    public async Task ACancelledLookupOfTheConfigurationGatewayPassesTheCancelUpNotATreeWithoutItsStores()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Cancels.Of<IConfigurationGateway>());
        var stores = Stores(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([]));

        Cancels.ShouldBeTheCancel((await Provider(stores.Object, gateways.Object).Load(TestContext.Current.CancellationToken)).WithoutValue());
    }
}
