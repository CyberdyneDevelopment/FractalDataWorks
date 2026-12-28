using System;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.MsSql;
using Fdw.Services.Descriptions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Connections.Tests;

/// <summary>FDW-10939: the saves of a connection under a name another tenant has.</summary>
public sealed class ConnectionTenantSaveTests : TenantSaveTestsBase<IConnectionImplementationConfiguration, ConnectionDomainConfiguration>
{
    public ConnectionTenantSaveTests()
        : base("Connection")
    {
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new ConnectionDomainConfigurationPocoMapper());
        PocoMapperCollection.RegisterMember(new MsSqlConnectionConfigurationPocoMapper());
    }

    private protected override DomainConfigurationProviderBase<IConnectionImplementationConfiguration, ConnectionDomainConfiguration> Provider(
        TenantRows<ConnectionDomainConfiguration> rows)
    {
        var writer = new Mock<IDescriptionWriter>();
        writer.SetReturnsDefault(Task.FromResult(GenericResult.Success()));
        return new ConnectionConfigurationProvider(
            NullLogger<ConnectionConfigurationProvider>.Instance, rows.Gateways, TenantRows<ConnectionDomainConfiguration>.Store, TenantRows<ConnectionDomainConfiguration>.Schema,
            "Connection", new Lazy<IConfigurationPlacement>(() => new UnavailablePlacement()), writer.Object, Mock.Of<IDescriptionQueries>(), new UnavailableAppLinks(),
            new Lazy<IConnectionPurposeGate>(() => new PurposeGateDouble()));
    }

    private protected override IConnectionImplementationConfiguration Record() => new MsSqlConnectionConfiguration();
}
