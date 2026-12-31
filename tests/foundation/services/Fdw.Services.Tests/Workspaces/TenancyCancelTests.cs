using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Organizations;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-6830: a configuration gateway lookup or a read that was cancelled is handed up as a cancel by the organization, tenant and tenant access
/// lookups, never as "the store is unavailable" or "the read failed".
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class TenancyCancelTests
{
    private static readonly Guid Tenant = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

    private static Unsuccessful Stopped => Cancelled.From(ResultsResultCodes.ByName("Cancelled"));

    private static IConfigurationGatewayProvider Gateways(Result<IConfigurationGateway> answer)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(answer);
        return gateways.Object;
    }

    // The one tenant there is, so the lookups go on to the store of its features, its roles and its members.
    private static ITenantConfigurationProvider Tenants()
    {
        var tenants = new Mock<ITenantConfigurationProvider>();
        tenants.Setup(t => t.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyList<ITenantImplementationConfiguration>>.Succeeded(
            [new NormalTenantConfiguration { Id = Tenant, Name = "Acme", Slug = "acme", IsActive = true }]));
        return tenants.Object;
    }

    private static TenantTables Tables() => new("ConfigurationDb", "tenant", "TenantFeatures", "TenantRoles", "UserTenantsConfiguration");

    [Fact]
    public async Task AnOrganizationLookupWhoseGatewayWasCancelledPassesTheCancelUp()
    {
        var provider = new OrganizationConfigurationProvider(
            NullLogger<OrganizationConfigurationProvider>.Instance, Gateways(Stopped.ToResult<IConfigurationGateway>()), "ConfigurationDb", "tenant", "OrganizationConfiguration");

        var found = await provider.Get(Guid.NewGuid(), TestContext.Current.CancellationToken);

        found.IsCancelled.ShouldBeTrue(found.CurrentMessage);
        found.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ATenantLookupWhoseGatewayWasCancelledPassesTheCancelUp()
    {
        var provider = new TenantProvider(
            Tenants(), Gateways(Stopped.ToResult<IConfigurationGateway>()), Tables, NullLogger<TenantProvider>.Instance);

        var found = await provider.Get(TestContext.Current.CancellationToken);

        found.IsCancelled.ShouldBeTrue(found.CurrentMessage);
        found.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ATenantLookupWhoseReadWasCancelledPassesTheCancelUp()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<TenantFeatureRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Stopped.ToResult<IEnumerable<TenantFeatureRow>>());
        var provider = new TenantProvider(
            Tenants(), Gateways(Result<IConfigurationGateway>.Succeeded(gateway.Object)), Tables, NullLogger<TenantProvider>.Instance);

        var found = await provider.Get(TestContext.Current.CancellationToken);

        found.IsCancelled.ShouldBeTrue(found.CurrentMessage);
        found.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
