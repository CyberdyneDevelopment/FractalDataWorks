using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions.Caching;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Limits;
using Microsoft.Extensions.Caching.Memory;

namespace Fdw.Services.Data.Etl.Tests;

/// <summary>
/// FDW-10803: the ETL data gateway resolves a store's record only, stating
/// <see cref="ConfigurationReadOptions.WithoutFilledMembers"/>, so the resolution fills no member another
/// domain supplies and needs no DescriptionLanguage setting to read a description. Without it the etl host
/// does not start when that setting is absent: the fill reads a description it cannot resolve and refuses
/// recovery. The API gateway (<c>DataGatewayService</c>) already states the option; this holds the ETL copy
/// to the same.
/// </summary>
public sealed class EtlDataGatewayWithoutFilledMembersTests
{
    private static EtlDataGateway Gateway(
        Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>> dataStoreConfig)
    {
        var limits = new Mock<IConnectionLimitResolver>();
        // No limits, so a command is admitted without a connection being opened: the resolution read runs first.
        limits
            .Setup(r => r.Resolve(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(GenericResult<IReadOnlyList<ConnectionLimitConfiguration>>.Success([]));

        return new EtlDataGateway(
            loggerFactory: null,
            connectionProvider: Mock.Of<IDataConnectionProvider>(),
            platformConnections: Mock.Of<IPlatformConnectionProvider>(),
            dataSetProvider: Mock.Of<IDataSetConfigurationProvider>(),
            dataStoreConfigProvider: dataStoreConfig.Object,
            limitResolver: limits.Object,
            counters: new ConnectionLimitCounterStore(),
            fieldTransformations: null!,
            dataStoreProvider: null,
            cache: new DataGatewayResultCache(new MemoryCache(new MemoryCacheOptions()), null),
            options: new MainDataGatewayConfiguration { IsEnabled = true, EnableCache = true },
            connectionConfigProvider: Mock.Of<IConnectionConfigurationProvider>());
    }

    // A cacheable query: the gateway resolves its connection kind before the cache is read, and that
    // resolution reads the store's record. ClaimsRows is false by default, so the command is not a claim.
    private static QueryCommand<Dictionary<string, object?>> CacheableQuery() =>
        new()
        {
            Metadata = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                [CachePolicy.CacheEnabledKey] = true,
            },
        };

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task TheStoreIsResolvedWithoutFillingItsMembers()
    {
        var dataStoreConfig = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();

        // An absent row is a Success carrying no value — exactly how the provider answers a store that is not
        // there — whichever overload the gateway calls. The result is therefore the same either way, so only
        // the Verify below tells a record-only read from a filling one.
        dataStoreConfig
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataStoreImplementationConfiguration>.Success(null!));
        dataStoreConfig
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataStoreImplementationConfiguration>.Success(null!));

        var result = await Gateway(dataStoreConfig).Execute<Dictionary<string, object?>>(
            CacheableQuery(),
            new DataStoreTarget("OpsDb", "dbo", "Runs"),
            useCache: true,
            CancellationToken.None);

        // The store is absent, so the command cannot run; what matters is how its store was read.
        result.IsSuccess.ShouldBeFalse();

        // The read states WithoutFilledMembers (FillsMembers is false). The pre-FDW-10803 code called the
        // filling overload, which does not satisfy this, so this fails without the change.
        dataStoreConfig.Verify(
            p => p.Get(
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.Is<ConfigurationReadOptions>(o => !o.FillsMembers),
                It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
    }
}
