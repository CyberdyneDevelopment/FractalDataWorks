using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Authorization.Tests;

/// <summary>A new tenant's default organization starts with the roles of the global tenant's default organization, written as the new tenant (FDW-10579).</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Security")]
public sealed class StartingRolesOfDefaultOrganizationTests
{
    private static readonly Guid CallerTenant = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid NewTenant = new("11111111-0000-0000-0000-000000000002");
    private static readonly Guid Home = new("44444444-0000-0000-0000-000000000001");
    private static readonly Guid Main = new("44444444-0000-0000-0000-000000000002");

    private static readonly NewOrganization Request = new(NewTenant, "Beta", "main", new NewOrganizationWorkspace(Guid.NewGuid()), IsDefault: true);

    private readonly Mock<IOrganizationConfigurationProvider> _organizations = new();
    private readonly Mock<IOrganizationRoleConfigurationProvider> _roles = new();
    private readonly Accessor _authentication = new() { Current = Mock.Of<IAuthenticationContext>(caller => caller.ActiveTenantId == CallerTenant) };
    private readonly List<IOrganizationRoleImplementationConfiguration> _stored = [];
    private readonly List<Guid?> _writtenAs = [];

    public StartingRolesOfDefaultOrganizationTests()
    {
        _organizations.Setup(o => o.GetDefault(PlatformTenants.GlobalTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IOrganizationImplementationConfiguration>.Success(Mock.Of<IOrganizationImplementationConfiguration>(o => o.Id == Home)));
        _roles.Setup(r => r.Get(ConfigurationLevels.Children, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Success([.. _stored]));
        _roles.Setup(r => r.Save(It.IsAny<OrganizationRoleImplementationConfiguration>(), "OrganizationRole", "OrganizationRole", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IOrganizationRoleImplementationConfiguration role, string _, string _, string _, CancellationToken _) =>
            {
                _writtenAs.Add(_authentication.Current?.ActiveTenantId);
                _stored.Add(role);
            })
            .ReturnsAsync(GenericResult.Success());
        _roles.Setup(r => r.Delete(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string name, CancellationToken _) =>
            {
                _writtenAs.Add(_authentication.Current?.ActiveTenantId);
                _stored.RemoveAll(role => string.Equals(role.Name, name, StringComparison.Ordinal));
            })
            .ReturnsAsync(GenericResult.Success());
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private StartingRolesOfDefaultOrganization Part => new(_organizations.Object, _roles.Object, _authentication);

    private void Has(Guid organization, string name, params string[] permissions)
        => _stored.Add(new OrganizationRoleImplementationConfiguration
        {
            Name = $"{organization}:{name}",
            OrganizationId = organization,
            RoleName = name,
            Description = name + " role",
            IsBuiltIn = true,
            Permissions = [.. permissions.Select(permission => new OrganizationRolePermissionConfiguration { PermissionName = permission })],
        });

    [Fact]
    public async Task EveryRoleOfTheGlobalOrganizationIsCopiedWithItsPermissionsAsTheNewTenant()
    {
        Has(Home, "Administrator", "organizations:read", "organizations:write");
        Has(Home, "Member", "organizations:read");
        Has(Guid.NewGuid(), "Secret", "organizations:write");
        var caller = _authentication.Current;

        var made = await Part.Make(Request, Main, Token);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        var copies = _stored.Where(role => role.OrganizationId == Main).ToArray();
        copies.Select(role => role.RoleName).ShouldBe(["Administrator", "Member"], ignoreOrder: true);
        copies.Single(role => string.Equals(role.RoleName, "Administrator", StringComparison.Ordinal)).Permissions.Select(permission => permission.PermissionName)
            .ShouldBe(["organizations:read", "organizations:write"], ignoreOrder: true);
        copies.ShouldAllBe(role => role.IsBuiltIn && role.Description == role.RoleName + " role");
        _writtenAs.ShouldBe([NewTenant, NewTenant]);
        _authentication.Current.ShouldBeSameAs(caller);
    }

    [Fact]
    public async Task AGlobalOrganizationWithNoRolesRefusesTheTenantAndTellsWhatIsMissing()
    {
        Has(Guid.NewGuid(), "Member", "organizations:read");

        var allowed = await Part.Check(Request, Token);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages[^1].Code.ShouldBe("AUTHORIZATION-22761");
        allowed.Messages[^1].ShouldBeAssignableTo<IClientMessage>().ClientText
            .ShouldBe("A new tenant starts with the roles of the global tenant's default organization, and it has none. Add a role to it first");
        _writtenAs.ShouldBeEmpty();
    }

    [Fact]
    public async Task AGlobalTenantWithNoDefaultOrganizationRefusesTheTenantWithTheReadsOwnFailure()
    {
        _organizations.Setup(o => o.GetDefault(PlatformTenants.GlobalTenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IOrganizationImplementationConfiguration>.Failure(new GenericMessage("no default organization")));

        (await Part.Check(Request, Token)).CurrentMessage.ShouldBe("no default organization");
    }

    [Fact]
    public async Task ARoleThatCannotBeWrittenFailsThePartAndPutsTheCallerBack()
    {
        Has(Home, "Member", "organizations:read");
        var caller = _authentication.Current;
        _roles.Setup(r => r.Save(It.IsAny<OrganizationRoleImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new GenericMessage("the store is down")));

        (await Part.Make(Request, Main, Token)).IsFailure.ShouldBeTrue();

        _authentication.Current.ShouldBeSameAs(caller);
    }

    [Fact]
    public async Task RemoveTakesTheCopiesAwayAsTheNewTenantAndLeavesTheOthers()
    {
        Has(Home, "Member", "organizations:read");
        Has(Main, "Member", "organizations:read");

        var removed = await Part.Remove(Request, Main, Token);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        _stored.ShouldHaveSingleItem().OrganizationId.ShouldBe(Home);
        _writtenAs.ShouldBe([NewTenant]);
    }

    // The undo of a tenant removes its organization a second time.
    [Fact]
    public async Task ASecondRemoveFindsNothingAndSucceeds()
    {
        Has(Home, "Member", "organizations:read");
        Has(Main, "Member", "organizations:read");
        (await Part.Remove(Request, Main, Token)).IsSuccess.ShouldBeTrue();

        var again = await Part.Remove(Request, Main, Token);

        again.IsSuccess.ShouldBeTrue(again.CurrentMessage);
        _stored.ShouldHaveSingleItem().OrganizationId.ShouldBe(Home);
        _writtenAs.ShouldBe([NewTenant]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyATenantsDefaultOrganizationAsksForStartingRoles(bool isDefault)
        => (Request with { IsDefault = isDefault }).Parts.Contains(Part.Part, StringComparer.Ordinal).ShouldBe(isDefault);

    private sealed class Accessor : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }
}
