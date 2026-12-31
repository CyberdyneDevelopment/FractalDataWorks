using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>FDW-10001: <c>PATCH /connections/{Name}/organization</c> changes whose a connection is, and refuses a request that does not say where it goes.</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Api")]
public sealed class SetConnectionOrganizationEndpointTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Finance = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    private readonly Mock<IConnectionConfigurationProvider> _connections = new(MockBehavior.Strict);
    private readonly MockConnectionConfiguration _warehouse = new()
    {
        Id = Guid.CreateVersion7(), Name = "Warehouse", Domain = "Connection", Implementation = MockConnectionType.OptionName, SchemaDiscovery = "None",
    };

    private sealed class Probe(IConnectionConfigurationProvider connections, IConnectionTenants tenants, ConnectionOwner owner, ISystemRoleConfiguration roles)
        : SetConnectionOrganizationEndpointBase(connections, tenants, owner, roles);

    private Probe Endpoint(bool there = true)
    {
        _connections.Setup(c => c.Get("Warehouse", It.IsAny<CancellationToken>()))
            .ReturnsAsync((there ? Result<IConnectionImplementationConfiguration>.Succeeded(_warehouse) : Result<IConnectionImplementationConfiguration>.NoValue()));
        _connections.Setup(c => c.Update(It.IsAny<IConnectionImplementationConfiguration>(), "Connection", MockConnectionType.OptionName, "Warehouse", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());

        var tenants = new Mock<IConnectionTenants>();
        tenants.Setup(t => t.TenantOf(_warehouse.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        var authority = new Mock<IScopeAuthority>();
        authority.Setup(a => a.May(It.IsAny<string>(), It.IsAny<ThingScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var scope = new Mock<IOrganizationScope>();
        scope.Setup(s => s.TenantOf(It.IsAny<string>(), Finance, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations.Setup(o => o.Get(Finance, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IOrganizationImplementationConfiguration>.Succeeded(Mock.Of<IOrganizationImplementationConfiguration>(o => o.Id == Finance && o.IsActive)));
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(false);

        return Factory.Create<Probe>(_connections.Object, tenants.Object, new ConnectionOwner(authority.Object, scope.Object, organizations.Object), roles.Object);
    }

    private async Task<Probe> Sent(Guid? organizationId, bool? wholeTenant, bool there = true)
    {
        var endpoint = Endpoint(there);
        await endpoint.HandleAsync(
            new SetConnectionOrganizationRequest { Name = "Warehouse", OrganizationId = organizationId, WholeTenant = wholeTenant }, TestContext.Current.CancellationToken);
        return endpoint;
    }

    private void Saves(int times)
        => _connections.Verify(
            c => c.Update(It.IsAny<IConnectionImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(times));

    [Fact]
    public async Task AConnectionGoesToTheOrganizationTheRequestStates()
    {
        var endpoint = await Sent(Finance, null);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.OrganizationId.ShouldBe(Finance);
        _warehouse.OrganizationId.ShouldBe(Finance);
        Saves(1);
    }

    [Fact]
    public async Task AConnectionOfAnOrganizationGoesToTheWholeTenantWhenTheRequestStatesIt()
    {
        _warehouse.OrganizationId = Finance;

        var endpoint = await Sent(null, true);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        _warehouse.OrganizationId.ShouldBeNull();
        Saves(1);
    }

    [Fact]
    public async Task AConnectionThatIsThereAlreadyIsNotWritten()
    {
        _warehouse.OrganizationId = Finance;

        (await Sent(Finance, null)).HttpContext.Response.StatusCode.ShouldBe(200);

        Saves(0);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ARequestThatStatesNoPlaceOrTwoIsRefused(bool statesOrganization, bool? wholeTenant)
    {
        _warehouse.OrganizationId = Finance;

        (await Sent(statesOrganization ? Finance : null, wholeTenant)).HttpContext.Response.StatusCode.ShouldBe(400);

        _warehouse.OrganizationId.ShouldBe(Finance);
        Saves(0);
    }

    [Fact]
    public async Task AConnectionTheCallerCannotSeeIsNotFound()
        => (await Sent(Finance, null, there: false)).HttpContext.Response.StatusCode.ShouldBe(404);
}
