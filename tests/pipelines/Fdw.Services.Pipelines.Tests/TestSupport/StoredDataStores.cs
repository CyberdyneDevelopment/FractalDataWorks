using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Pipelines.Tests.TestSupport;

/// <summary>The data store provider over a table held in memory.</summary>
internal static class StoredDataStores
{
    /// <summary>The domain, which is also its table.</summary>
    internal const string Domain = "DataStore";

    /// <summary>The kind of every stored data store.</summary>
    internal const string Kind = "Held";

    /// <summary>Makes a row of the table.</summary>
    internal static DataStoreDomainConfiguration Row(Guid id, string name, Guid connectionId)
        => new() { Id = id, Name = name, Domain = Domain, Implementation = Kind, ConnectionId = connectionId };

    /// <summary>Makes the provider without a kind.</summary>
    internal static DataStoreConfigurationProvider Over(TenantRows<DataStoreDomainConfiguration> rows)
    {
        var placement = new Mock<IConfigurationPlacement>();
        placement.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        var writer = new Mock<IDescriptionWriter>();
        writer.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        var reader = new Mock<IDescriptionReader>();
        reader.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        var purposes = new Mock<IConnectionPurposeGate>();
        purposes.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        var cited = new Mock<ICitedConfigurations>();
        cited.Setup(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICitedState>.Success(CitedStates.Current));
        return new DataStoreConfigurationProvider(
            NullLogger<DataStoreConfigurationProvider>.Instance, rows.Gateways, TenantRows<DataStoreDomainConfiguration>.Store,
            TenantRows<DataStoreDomainConfiguration>.Schema, Domain, placement.Object, Mock.Of<IAuthenticationContextAccessor>(), Mock.Of<ICrossTenantChangePolicy>(),
            writer.Object, reader.Object, Mock.Of<IDescriptionQueries>(), new Lazy<ICitedConfigurations>(() => cited.Object),
            new Lazy<IConnectionPurposeGate>(() => purposes.Object));
    }

    /// <summary>Makes the provider with a kind that answers each data store.</summary>
    internal static DataStoreConfigurationProvider Readable(TenantRows<DataStoreDomainConfiguration> rows)
    {
        var implementation = new Mock<IConfigurationWriteParticipant<IDataStoreImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(DataStoreImplementationConfiguration));
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, CancellationToken _) =>
                GenericResult<IDataStoreImplementationConfiguration>.Success(new DataStoreImplementationConfiguration { Id = id }));

        var provider = Over(rows);
        var registered = provider.Register(Kind, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }
}
