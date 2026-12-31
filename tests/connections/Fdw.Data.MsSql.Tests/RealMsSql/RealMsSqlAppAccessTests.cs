using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Apps;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The apps a tenant and an organization have are kept, read back and taken away on a real SQL Server (FDW-9996, FDW-9997).</summary>
public sealed class RealMsSqlAppAccessTests(AppDatabaseFixture fixture) : IClassFixture<AppDatabaseFixture>
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATenantHasWhatWasSwitchedOnForItAndNoOtherTenantDoes()
    {
        var tenant = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var (access, first, second) = await Access(tenant);

        Succeeds(await access.SetForTenant(tenant, first, true, TestContext.Current.CancellationToken));

        (await IsOn(access, tenant, first)).ShouldBeTrue();
        (await IsOn(access, tenant, second)).ShouldBeFalse();
        (await IsOn(access, other, first)).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAppIsTakenAwayAndGivenAgain()
    {
        var tenant = Guid.CreateVersion7();
        var (access, app, kept) = await Access(tenant);
        Succeeds(await access.SetForTenant(tenant, app, true, TestContext.Current.CancellationToken));
        Succeeds(await access.SetForTenant(tenant, kept, true, TestContext.Current.CancellationToken));

        Succeeds(await access.SetForTenant(tenant, app, false, TestContext.Current.CancellationToken));
        (await IsOn(access, tenant, app)).ShouldBeFalse();
        (await IsOn(access, tenant, kept)).ShouldBeTrue();

        Succeeds(await access.SetForTenant(tenant, app, true, TestContext.Current.CancellationToken));
        (await IsOn(access, tenant, app)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATenantHoldsAnAppOnce()
    {
        fixture.RequireDatabase();
        var tenant = Guid.CreateVersion7();
        var app = Guid.CreateVersion7();
        const string insert = "INSERT app.TenantApp (Id, AppId, TenantId) VALUES (NEWID(), @app, @tenant);";
        await fixture.Rows(insert, ("@app", app), ("@tenant", tenant));

        // What refuses it when two switches pass the provider's check at the same moment.
        (await Should.ThrowAsync<SqlException>(() => fixture.Rows(insert, ("@app", app), ("@tenant", tenant)))).Message.ShouldContain("UX_TenantApp_Tenant_App_Current");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnOrganizationTakesTheLastAppAwayAndGetsItBack()
    {
        var tenant = Guid.CreateVersion7();
        var organization = Guid.CreateVersion7();
        var (access, app, lacked) = await Access(tenant);
        Succeeds(await access.SetForTenant(tenant, app, true, TestContext.Current.CancellationToken));
        (await HeldBy(access, organization)).ShouldBe([app]);

        Succeeds(await access.SetForOrganization(organization, app, false, TestContext.Current.CancellationToken));
        (await HeldBy(access, organization)).ShouldBeEmpty();
        (await HeldBy(access, Guid.CreateVersion7())).ShouldBe([app]);

        Succeeds(await access.SetForOrganization(organization, app, true, TestContext.Current.CancellationToken));
        (await HeldBy(access, organization)).ShouldBe([app]);
        (await access.SetForOrganization(organization, lacked, true, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARetiredRowNeitherGivesNorTakesAnApp()
    {
        var tenant = Guid.CreateVersion7();
        var organization = Guid.CreateVersion7();
        var (access, app, kept) = await Access(tenant);
        Succeeds(await access.SetForTenant(tenant, app, true, TestContext.Current.CancellationToken));
        Succeeds(await access.SetForTenant(tenant, kept, true, TestContext.Current.CancellationToken));
        Succeeds(await access.SetForOrganization(organization, kept, false, TestContext.Current.CancellationToken));
        (await HeldBy(access, organization)).ShouldBe([app]);

        await fixture.Rows("UPDATE app.OrganizationAppRemoval SET IsCurrent = 0, IsDeleted = 1 WHERE OrganizationId = @organization", ("@organization", organization));
        (await HeldBy(access, organization)).ShouldBe([app, kept], ignoreOrder: true);

        await fixture.Rows("UPDATE app.TenantApp SET IsCurrent = 0, IsDeleted = 1 WHERE TenantId = @tenant", ("@tenant", tenant));
        (await IsOn(access, tenant, app)).ShouldBeFalse();
        (await IsOn(access, tenant, kept)).ShouldBeFalse();
    }

    private static async Task<string[]> HeldBy(AppAccessProvider access, Guid organization)
    {
        var listed = await access.ForOrganization(organization, TestContext.Current.CancellationToken);
        Succeeds(listed);
        return [.. listed.ShouldHaveSucceeded().Where(state => state.Enabled).Select(state => state.Name)];
    }

    // The provider over the scratch database, with two apps saved; every organization is one of the tenant.
    private async Task<(AppAccessProvider Access, string First, string Second)> Access(Guid tenant)
    {
        fixture.RequireDatabase();
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), fixture.Open) { KeepsSingleStatements = true };
        var apps = new AppConfigurationProvider(
            NullLogger<AppConfigurationProvider>.Instance, gateway, AppDatabaseFixture.StoreName, AppDatabaseFixture.Schema, "App", "AppResource");
        apps.Register("DataPortal", new AppImplementationConfigurationProvider(
            NullLogger<AppImplementationConfigurationProvider>.Instance, gateway, AppDatabaseFixture.StoreName, AppDatabaseFixture.Schema, "AppConfiguration"));

        var authority = new Mock<IScopeAuthority>();
        authority.Setup(a => a.May(It.IsAny<string>(), It.IsAny<ThingScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var organizations = new Mock<IOrganizationScope>();
        organizations.Setup(o => o.TenantOf(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(tenant));
        return (
            new AppAccessProvider(
                apps, gateway, new AppAccessTables(AppDatabaseFixture.StoreName, AppDatabaseFixture.Schema, "TenantApp", "OrganizationAppRemoval"), authority.Object,
                organizations.Object, Mock.Of<IAuthenticationContextAccessor>(), NullLogger<AppAccessProvider>.Instance),
            await Saved(apps), await Saved(apps));
    }

    private static async Task<string> Saved(AppConfigurationProvider apps)
    {
        var name = $"access-{Guid.CreateVersion7():N}";
        Succeeds(await apps.Save(
            new AppImplementationConfiguration
            {
                Name = name,
                Slug = name,
                DisplayName = "Access",
                Services = [new AppServiceConfiguration { ServiceName = "DataSet", Ordinal = 0 }],
            },
            "App", "DataPortal", name, TestContext.Current.CancellationToken));
        return name;
    }

    private static async Task<bool> IsOn(AppAccessProvider access, Guid tenant, string app)
    {
        var listed = await access.ForTenant(tenant, TestContext.Current.CancellationToken);
        Succeeds(listed);
        return listed.ShouldHaveSucceeded().Single(state => string.Equals(state.Name, app, StringComparison.Ordinal)).Enabled;
    }

    private static void Succeeds(Result result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    private static void Succeeds<T>(Result<T> result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));
}
