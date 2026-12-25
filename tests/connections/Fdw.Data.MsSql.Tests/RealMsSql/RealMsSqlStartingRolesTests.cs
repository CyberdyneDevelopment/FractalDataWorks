using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Organizations;
using Fdw.Services.Organizations.Configuration;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// The starting roles of a new tenant on a real SQL Server with its row security (FDW-10579): made by a person who acts in the global tenant, they are the new tenant's rows.
/// </summary>
public sealed class RealMsSqlStartingRolesTests(TenantDatabaseFixture fixture) : IClassFixture<TenantDatabaseFixture>
{
    private const string Current = " WHERE TenantId = @tenant AND IsCurrent = 1 AND IsDeleted = 0";

    private readonly Accessor _authentication = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ANewTenantsRolesAreItsOwnRowsAndItsMembersReadThem()
    {
        var administrator = await GlobalAdministratorWithRoles();
        var before = await Counts(TenantHost.Global);

        var made = await (await Host(administrator, TenantHost.Accepted(OrganizationParts.DefaultWorkspace))).Writer.Create(New(), Token);

        Succeeds(made);
        (await Counts(made.Value)).ShouldBe((2, 2, 3));
        (await Counts(TenantHost.Global)).ShouldBe(before);

        var organization = await DefaultOrganization(made.Value);
        var own = (await RolesSeenBy(await fixture.Person(made.Value), made.Value)).Where(role => role.OrganizationId == organization).ToArray();
        own.Select(role => role.RoleName).ShouldBe(["Administrator", "Member"], ignoreOrder: true);
        own.Single(role => string.Equals(role.RoleName, "Administrator", StringComparison.Ordinal)).Permissions.Select(permission => permission.PermissionName)
            .ShouldBe(["organizations:read", "organizations:write"], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMemberOfAnotherTenantDoesNotReadTheNewTenantsRoles()
    {
        var host = await Host(await GlobalAdministratorWithRoles(), TenantHost.Accepted(OrganizationParts.DefaultWorkspace));
        var first = await host.Writer.Create(New(), Token);
        Succeeds(first);
        var second = await host.Writer.Create(New(), Token);
        Succeeds(second);

        var seen = await RolesSeenBy(await fixture.Person(second.Value), second.Value);

        seen.Select(role => role.OrganizationId).ShouldNotContain(await DefaultOrganization(first.Value));
        seen.Select(role => role.OrganizationId).ShouldContain(await DefaultOrganization(second.Value));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ALaterPartThatFailsRemovesTheRolesAgain()
    {
        var administrator = await GlobalAdministratorWithRoles();
        var before = await Live();
        var workspaces = new Mock<ICreatedWith<NewOrganization>>();
        workspaces.SetupGet(w => w.Part).Returns(OrganizationParts.DefaultWorkspace);
        workspaces.SetupGet(w => w.Order).Returns(30);
        workspaces.Setup(w => w.Check(It.IsAny<NewOrganization>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        workspaces.Setup(w => w.Make(It.IsAny<NewOrganization>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                (await Live()).ShouldBe(before + 2);
                return GenericResult.Failure(new GenericMessage("no workspace"));
            });
        workspaces.Setup(w => w.Remove(It.IsAny<NewOrganization>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        var made = await (await Host(administrator, workspaces.Object)).Writer.Create(New(), Token);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldBe("no workspace");
        (await Live()).ShouldBe(before);
    }

    private static NewTenant New()
    {
        var name = $"tenant-{Guid.CreateVersion7():N}";
        return new NewTenant(name, name, null, null, "Normal", "default", new NewOrganizationWorkspace(Guid.CreateVersion7()));
    }

    private static void Succeeds(IGenericResult result) => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    // The host of a person who acts in the global tenant. The connection follows the authentication context, as a host's does.
    private async Task<TenantHost> Host(Guid administrator, ICreatedWith<NewOrganization> workspaces)
    {
        _authentication.Current = Mock.Of<IAuthenticationContext>(caller => caller.UserId == administrator.ToString() && caller.ActiveTenantId == TenantHost.Global);
        Func<Task<SqlConnection>> open = () => _authentication.Current is TenantRunAuthenticationContext run
            ? fixture.OpenRun(run.PrincipalId, run.ActiveTenantId!.Value)
            : fixture.OpenAs(administrator, TenantHost.Global);
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), open);
        var organizations = new OrganizationConfigurationProvider(
            NullLogger<OrganizationConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "Organization");
        organizations.Register("Organization", new OrganizationImplementationConfigurationProvider(
            NullLogger<OrganizationImplementationConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "OrganizationConfiguration"));
        return await TenantHost.Over(fixture, open, workspaces, new StartingRolesOfDefaultOrganization(organizations, Roles(gateway), _authentication));
    }

    // The roles as a host registers them. No role here has a description, so the writer of descriptions accepts every write.
    private OrganizationRoleConfigurationProvider Roles(SqlServerConfigurationGateway gateway)
    {
        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<string>.Success("en-US"));
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        writer.Setup(w => w.DeleteAbout(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        var reader = new Mock<IDescriptionReader>();
        reader.Setup(r => r.ReadMany(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, DescriptionEntry>>.Success(new Dictionary<Guid, DescriptionEntry>()));
        var roles = new OrganizationRoleConfigurationProvider(
            NullLogger<OrganizationRoleConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "OrganizationRole", writer.Object,
            new DescriptionQueries(writer.Object, reader.Object, gateway, Mock.Of<IServiceScopeFactory>(), _authentication, new DefaultDescriptionServiceType(), "Description"));
        roles.Register("OrganizationRole", new OrganizationRoleImplementationConfigurationProvider(
            NullLogger<OrganizationRoleImplementationConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "OrganizationRoleConfiguration"));
        return roles;
    }

    // The global tenant with its default organization and the two roles the seeds give it, made once for the tests of this class; and a person who acts in it.
    private async Task<Guid> GlobalAdministratorWithRoles()
    {
        var host = await TenantHost.Over(fixture, null, TenantHost.Accepted(OrganizationParts.DefaultWorkspace));
        if ((await fixture.Rows("SELECT RowId FROM tenant.Organization" + Current, ("@tenant", TenantHost.Global))).Count == 0)
        {
            var home = new OrganizationImplementationConfiguration
            {
                Id = Guid.CreateVersion7(), TenantId = TenantHost.Global, Slug = "default", IsDefault = true, IsActive = true, DefaultWorkspaceId = Guid.CreateVersion7(),
            };
            Succeeds(await host.Organizations.Create(home, "Organization", "Organization", "Home", Token));
            var roles = Roles(new SqlServerConfigurationGateway(await fixture.Store(), () => fixture.OpenIn(TenantHost.Global)));
            Succeeds(await Save(roles, home.Id, "Administrator", "organizations:read", "organizations:write"));
            Succeeds(await Save(roles, home.Id, "Member", "organizations:read"));
        }

        return await fixture.Person(TenantHost.Global);
    }

    private static Task<IGenericResult> Save(OrganizationRoleConfigurationProvider roles, Guid organization, string name, params string[] permissions)
        => roles.Save(
            new OrganizationRoleImplementationConfiguration
            {
                Name = $"{organization}:{name}",
                OrganizationId = organization,
                RoleName = name,
                IsBuiltIn = true,
                Permissions = [.. permissions.Select(permission => new OrganizationRolePermissionConfiguration { PermissionName = permission })],
            },
            "OrganizationRole", "OrganizationRole", $"{organization}:{name}", Token);

    private async Task<IReadOnlyList<IOrganizationRoleImplementationConfiguration>> RolesSeenBy(Guid person, Guid tenant)
    {
        var read = await Roles(new SqlServerConfigurationGateway(await fixture.Store(), () => fixture.OpenAs(person, tenant))).Get(ConfigurationLevels.Children, Token);
        Succeeds(read);
        return read.Value.ShouldNotBeNull();
    }

    private async Task<Guid> DefaultOrganization(Guid tenant)
        => (Guid)(await fixture.Rows("SELECT Id FROM tenant.Organization" + Current + " AND IsDefault = 1", ("@tenant", tenant))).ShouldHaveSingleItem()["Id"]!;

    private async Task<(int Roles, int Bodies, int Permissions)> Counts(Guid tenant)
    {
        var row = (await fixture.Rows(
            "SELECT (SELECT COUNT(*) FROM tenant.OrganizationRole" + Current + ") AS Roles, (SELECT COUNT(*) FROM tenant.OrganizationRoleConfiguration" + Current + ") AS Bodies, "
            + "(SELECT COUNT(*) FROM tenant.OrganizationRolePermission" + Current + ") AS Permissions;",
            ("@tenant", tenant))).ShouldHaveSingleItem();
        return ((int)row["Roles"]!, (int)row["Bodies"]!, (int)row["Permissions"]!);
    }

    // The roles of every tenant that are in force.
    private async Task<int> Live()
        => (int)(await fixture.Rows("SELECT COUNT(*) AS Roles FROM tenant.OrganizationRole WHERE IsCurrent = 1 AND IsDeleted = 0;")).ShouldHaveSingleItem()["Roles"]!;

    // Holds the context for the whole test: the accessor of a host is bound to one flow, and what a helper sets there is gone when it returns.
    private sealed class Accessor : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }
}
