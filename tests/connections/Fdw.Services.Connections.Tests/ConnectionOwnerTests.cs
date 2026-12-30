using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>FDW-10001: a connection goes to an active organization of its own tenant, by a caller who may write connections where it is and where it goes.</summary>
[Trait("Priority", "P0")]
public sealed class ConnectionOwnerTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherTenant = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Finance = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Legal = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Result Refused = Failure.From(new GenericMessage("no right there"));

    private readonly Mock<IScopeAuthority> _authority = new();
    private readonly Mock<IOrganizationScope> _scope = new();
    private readonly Mock<IOrganizationConfigurationProvider> _organizations = new();

    // A caller who may write connections everywhere, and organizations of one tenant that are active, unless a test says otherwise.
    private ConnectionOwner Owner(Guid? organizationTenant = null, bool active = true, bool there = true)
    {
        _authority.Setup(a => a.May("connections:write", It.IsAny<ThingScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        _scope.Setup(s => s.TenantOf("connections:write", It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(organizationTenant ?? Tenant));
        _organizations.Setup(o => o.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
            (there ? Result<IOrganizationImplementationConfiguration>.Succeeded(Mock.Of<IOrganizationImplementationConfiguration>(o => o.Id == id && o.IsActive == active)) : Result<IOrganizationImplementationConfiguration>.NoValue()));
        return new ConnectionOwner(_authority.Object, _scope.Object, _organizations.Object);
    }

    private void RefuseAt(Guid? organizationId)
        => _authority.Setup(a => a.May("connections:write", new ThingScope(Tenant, organizationId), It.IsAny<CancellationToken>())).ReturnsAsync(Refused);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnActiveOrganizationOfTheTenantIsAdmitted()
        => (await Owner().MayMakeIn("Warehouse", Tenant, Finance, Token)).IsSuccess.ShouldBeTrue();

    [Fact]
    public async Task AnOrganizationOfAnotherTenantIsRefused()
    {
        var made = await Owner(OtherTenant).MayMakeIn("Warehouse", Tenant, Finance, Token);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage!.ShouldContain(OtherTenant.ToString());
    }

    [Fact]
    public async Task AnOrganizationThatIsNotActiveIsRefused()
        => (await Owner(active: false).MayMakeIn("Warehouse", Tenant, Finance, Token)).CurrentMessage!.ShouldContain("not active");

    [Fact]
    public async Task AnOrganizationThatIsNotThereIsRefused()
        => (await Owner(there: false).MayMakeIn("Warehouse", Tenant, Finance, Token)).IsFailure.ShouldBeTrue();

    [Fact]
    public async Task AConnectionMovesBetweenOrganizationsTheCallerMayWriteIn()
        => (await Owner().MayMove("Warehouse", Tenant, Finance, Legal, Token)).IsSuccess.ShouldBeTrue();

    [Fact]
    public async Task AConnectionIsNotTakenFromAnOrganizationTheCallerMayNotWriteIn()
    {
        var owner = Owner();
        RefuseAt(Finance);

        var moved = await owner.MayMove("Warehouse", Tenant, Finance, Legal, Token);

        moved.CurrentMessage.ShouldBe("no right there");
        _scope.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task OnlyACallerWhoMayWriteInTheTenantOpensAConnectionToAllOfIt()
    {
        var owner = Owner();
        RefuseAt(null);

        (await owner.MayMove("Warehouse", Tenant, Finance, null, Token)).CurrentMessage.ShouldBe("no right there");
    }

    [Fact]
    public async Task AConnectionOfTheWholeTenantIsNotTakenByACallerOfOneOrganization()
    {
        var owner = Owner();
        RefuseAt(null);

        (await owner.MayMove("Warehouse", Tenant, null, Finance, Token)).CurrentMessage.ShouldBe("no right there");
    }
}
