using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Multitenancy;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Configuration;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// A tenant is renamed, deleted and brought back on a real SQL Server, and what belongs to it stays (FDW-9987). A save gives the tenant a new row, while roles, schedules and
/// role settings hold the row id of an earlier one.
/// </summary>
public sealed class RealMsSqlTenantTests(TenantDatabaseFixture fixture) : IClassFixture<TenantDatabaseFixture>
{
    private static readonly Guid Global = new("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARenamedTenantKeepsItsIdItsColorsAndWhatBelongsToIt()
    {
        var host = await Host();
        var made = await Make(host, "Normal");
        var (id, was) = (made.Id, made.Name);
        var organization = await Organization(host, id);
        await Belongings(id);
        var name = Text("renamed");

        Succeeds(await host.Writer.Update(id, new TenantChange(name, null, null), TestContext.Current.CancellationToken));
        var slug = Text("moved");
        Succeeds(await host.Tenants.Change(
            id,
            record =>
            {
                record.Slug = slug;
                return GenericResult.Success();
            },
            TestContext.Current.CancellationToken));

        var read = (await Read(host, id)).ShouldNotBeNull();
        read.Name.ShouldBe(name);
        read.Slug.ShouldBe(slug);
        read.Implementation.ShouldBe("Normal");
        read.PrimaryColor.ShouldBe(made.PrimaryColor);
        (await Read(host, name)).ShouldNotBeNull().Id.ShouldBe(id);
        (await Read(host, slug)).ShouldNotBeNull().Id.ShouldBe(id);
        (await Read(host, was)).ShouldBeNull();
        // Two versions: the change of the slug is one, and a rename alone is written in place.
        (await Versions(id)).ShouldBe((2, 1, 1));
        await StillThere(host, id, organization);
    }

    // A rename wrote the name alone, so what else the same change held was lost and the answer was still a success.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARenameKeepsWhatElseTheSameChangeHolds()
    {
        var host = await Host();
        var made = await Make(host, "Normal");
        var name = Text("renamed");

        Succeeds(await host.Writer.Update(made.Id, new TenantChange(name, false, null), TestContext.Current.CancellationToken));

        var read = (await Read(host, made.Id)).ShouldNotBeNull();
        read.Name.ShouldBe(name);
        read.IsActive.ShouldBeFalse();
        read.Slug.ShouldBe(made.Slug);
        read.PrimaryColor.ShouldBe(made.PrimaryColor);
        (await Read(host, made.Name)).ShouldBeNull();
        (await Versions(made.Id)).ShouldBe((2, 1, 1));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeletedTenantIsAnsweredNowhereAndComesBackAsItWas()
    {
        var host = await Host();
        var made = await Make(host, "Normal");
        var organization = await Organization(host, made.Id);
        await Belongings(made.Id);
        Succeeds(await host.Writer.Update(made.Id, new TenantChange(null, false, null), TestContext.Current.CancellationToken));

        Succeeds(await host.Writer.SetDeleted(made.Id, true, TestContext.Current.CancellationToken));

        (await Read(host, made.Id)).ShouldBeNull();
        (await Read(host, made.Slug)).ShouldBeNull();
        (await All(host)).ShouldNotContain(made.Id);
        (await Deleted(host)).ShouldContain(made.Id);

        Succeeds(await host.Writer.SetDeleted(made.Id, false, TestContext.Current.CancellationToken));

        var back = (await Read(host, made.Id)).ShouldNotBeNull();
        back.Name.ShouldBe(made.Name);
        back.Slug.ShouldBe(made.Slug);
        back.IsActive.ShouldBeFalse();
        back.PrimaryColor.ShouldBe(made.PrimaryColor);
        (await Deleted(host)).ShouldNotContain(made.Id);
        await StillThere(host, made.Id, organization);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeletedTenantWhoseNameWasTakenStaysDeleted()
    {
        var host = await Host();
        var first = await Make(host, "Normal");
        Succeeds(await host.Writer.Update(first.Id, new TenantChange(null, false, null), TestContext.Current.CancellationToken));
        Succeeds(await host.Writer.SetDeleted(first.Id, true, TestContext.Current.CancellationToken));
        var second = await Make(host, "Normal", first.Name);

        (await host.Writer.SetDeleted(first.Id, false, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        (await Read(host, first.Name)).ShouldNotBeNull().Id.ShouldBe(second.Id);
        (await Deleted(host)).ShouldContain(first.Id);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task UndoingATenantRemovesItsOrganizations()
    {
        var host = await Host();
        var made = await Make(host, "Normal");
        var organization = await Organization(host, made.Id);

        Succeeds(await host.Writer.Delete(made.Id, TestContext.Current.CancellationToken));

        (await Read(host, made.Id)).ShouldBeNull();
        var read = await host.Organizations.Get(organization, TestContext.Current.CancellationToken);
        Succeeds(read);
        read.Value.ShouldBeNull();
    }

    [Theory]
    [InlineData("Normal")]
    [InlineData("System")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATenantIsKeptInTheTableOfItsImplementation(string implementation)
    {
        var host = await Host();

        var made = await Make(host, implementation);

        made.Implementation.ShouldBe(implementation);
        made.PrimaryColor.ShouldBe("#101010");
        (await fixture.Rows(
            $"SELECT c.RowId FROM tenant.{implementation}TenantConfiguration c JOIN tenant.Tenants t ON t.RowId = c.TenantsRowId WHERE t.Id = @id AND c.IsCurrent = 1;",
            ("@id", made.Id))).ShouldHaveSingleItem();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ThereIsOneGlobalTenant()
    {
        await Host();

        // What refuses a second one when a write does not come through the writer.
        (await Should.ThrowAsync<SqlException>(() => fixture.Rows(
            "INSERT tenant.Tenants (Id, [Name], Domain, Implementation, Slug) VALUES (NEWID(), 'second', 'Tenant', 'Global', 'second');"))).Message.ShouldContain("UX_Tenants_Global_Current");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantIsChangedByAPersonActingInTheGlobalTenantAndByNoOther()
    {
        var host = await Host();
        var made = await Make(host, "Normal");
        var administrator = await fixture.Person(Global);
        var member = await fixture.Person(made.Id);
        var name = Text("changed");

        // Not only refused: the member's own save leaves the tenant as it was.
        var refused = await (await Host(() => fixture.OpenAs(member, made.Id))).Writer
            .Update(made.Id, new TenantChange(Text("refused"), null, null), TestContext.Current.CancellationToken);
        refused.IsFailure.ShouldBeTrue();
        (await Read(host, made.Id)).ShouldNotBeNull().Name.ShouldBe(made.Name);

        Succeeds(await (await Host(() => fixture.OpenAs(administrator, Global))).Writer
            .Update(made.Id, new TenantChange(name, null, null), TestContext.Current.CancellationToken));
        (await Read(host, made.Id)).ShouldNotBeNull().Name.ShouldBe(name);
    }

    // A refusal says why in its messages, so a failed assertion prints all of them.
    private static void Succeeds(IGenericResult result) => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    private static string Text(string word) => $"{word}-{Guid.CreateVersion7():N}";

    private static async Task<ITenantImplementationConfiguration?> Read(TenantHost host, Guid id)
    {
        var read = await host.Tenants.Get(id, TestContext.Current.CancellationToken);
        Succeeds(read);
        return read.Value;
    }

    private static async Task<ITenantImplementationConfiguration?> Read(TenantHost host, string nameOrSlug)
    {
        var read = await host.Tenants.Get(nameOrSlug, TestContext.Current.CancellationToken);
        Succeeds(read);
        return read.Value;
    }

    private static async Task<Guid[]> All(TenantHost host)
    {
        var read = await host.Tenants.Get(TestContext.Current.CancellationToken);
        Succeeds(read);
        return [.. read.Value.ShouldNotBeNull().Select(tenant => tenant.Id)];
    }

    private static async Task<Guid[]> Deleted(TenantHost host)
    {
        var read = await host.Tenants.GetDeleted(TestContext.Current.CancellationToken);
        Succeeds(read);
        return [.. read.Value.ShouldNotBeNull().Select(tenant => tenant.Id)];
    }

    private static async Task<ITenantImplementationConfiguration> Make(TenantHost host, string implementation, string? name = null)
    {
        var made = await host.Writer.Create(
            new NewTenant(name is { } stated ? stated : Text("tenant"), Text("slug"), null, null, implementation, "default"), TestContext.Current.CancellationToken);
        Succeeds(made);
        return (await Read(host, made.Value)).ShouldNotBeNull();
    }

    private static async Task<Guid> Organization(TenantHost host, Guid tenant)
    {
        var made = await host.OrganizationWriter.Create(new NewOrganization(tenant, "Default", "default", IsDefault: true), TestContext.Current.CancellationToken);
        Succeeds(made);
        return made.Value;
    }

    // One current row for the tenant in each table that holds a tenant's row id, as the seeds and the hosts write them.
    private async Task Belongings(Guid tenant)
        => await fixture.Rows(
            "DECLARE @row INT = (SELECT RowId FROM tenant.Tenants WHERE Id = @tenant AND IsCurrent = 1); "
            + "INSERT authz.RoleConfiguration (RoleId, TenantRowId, TenantId) VALUES (NEWID(), @row, @tenant); "
            + "INSERT sched.Schedule (Id, [Name], Domain, Implementation, TenantRowId, TenantId) VALUES (NEWID(), 'nightly', 'Schedule', 'Cron', @row, @tenant); "
            + "INSERT settings.RoleSetting (Id, [Name], Domain, Implementation, TenantId) VALUES (NEWID(), 'Viewer:Theme', 'RoleSetting', 'RoleSetting', @tenant); "
            + "INSERT settings.RoleSettingConfiguration (Id, RoleSettingRowId, TenantRowId, RoleName, SettingName, SettingValue, IsActive, TenantId) "
            + "VALUES (NEWID(), SCOPE_IDENTITY(), @row, 'Viewer', 'Theme', 'Dark', 1, @tenant);",
            ("@tenant", tenant));

    // The organization reads back, and each of the three rows is current and still refers to a row of this tenant.
    private async Task StillThere(TenantHost host, Guid tenant, Guid organization)
    {
        var read = await host.Organizations.Get(organization, TestContext.Current.CancellationToken);
        Succeeds(read);
        read.Value.ShouldNotBeNull().TenantId.ShouldBe(tenant);

        var row = (await fixture.Rows(
            "SELECT (SELECT COUNT(*) FROM authz.RoleConfiguration b JOIN tenant.Tenants t ON t.RowId = b.TenantRowId WHERE t.Id = @tenant AND b.IsCurrent = 1 AND b.IsDeleted = 0) AS Roles, "
            + "(SELECT COUNT(*) FROM sched.Schedule b JOIN tenant.Tenants t ON t.RowId = b.TenantRowId WHERE t.Id = @tenant AND b.IsCurrent = 1 AND b.IsDeleted = 0) AS Schedules, "
            + "(SELECT COUNT(*) FROM settings.RoleSettingConfiguration b JOIN tenant.Tenants t ON t.RowId = b.TenantRowId WHERE t.Id = @tenant AND b.IsCurrent = 1 AND b.IsDeleted = 0) AS Settings;",
            ("@tenant", tenant))).ShouldHaveSingleItem();
        ((int)row["Roles"]!, (int)row["Schedules"]!, (int)row["Settings"]!).ShouldBe((1, 1, 1));
    }

    // How many rows the tenant has, how many of them are current, and how many current implementation rows hang from the current one.
    private async Task<(int All, int Current, int Implementations)> Versions(Guid tenant)
    {
        var row = (await fixture.Rows(
            "SELECT COUNT(*) AS Versions, SUM(CAST(IsCurrent AS INT)) AS Currents, "
            + "(SELECT COUNT(*) FROM tenant.NormalTenantConfiguration c JOIN tenant.Tenants t ON t.RowId = c.TenantsRowId WHERE t.Id = @id AND t.IsCurrent = 1 AND c.IsCurrent = 1) AS Implementations "
            + "FROM tenant.Tenants WHERE Id = @id;",
            ("@id", tenant))).ShouldHaveSingleItem();
        return ((int)row["Versions"]!, (int)row["Currents"]!, (int)row["Implementations"]!);
    }

    // The providers as a host registers them, with the global tenant whose colors a new tenant takes.
    private async Task<TenantHost> Host(Func<Task<SqlConnection>>? open = null)
    {
        fixture.RequireDatabase();
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), open is { } stated ? stated : fixture.Open);
        var tenants = new TenantConfigurationProvider(
            NullLogger<TenantConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "Tenants");
        tenants.Register("Global", Implementation<GlobalTenantConfiguration>(gateway));
        tenants.Register("Normal", Implementation<NormalTenantConfiguration>(gateway));
        tenants.Register("System", Implementation<SystemTenantConfiguration>(gateway));
        var organizations = new OrganizationConfigurationProvider(
            NullLogger<OrganizationConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "Organization");
        organizations.Register("Organization", new OrganizationImplementationConfigurationProvider(
            NullLogger<OrganizationImplementationConfigurationProvider>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema, "OrganizationConfiguration"));

        if ((await fixture.Rows("SELECT RowId FROM tenant.Tenants WHERE Id = @id;", ("@id", Global))).Count == 0)
            Succeeds(await tenants.Create(Home(), "Tenant", "Global", "Home", TestContext.Current.CancellationToken));

        return new TenantHost(tenants, organizations, new TenantWriter(tenants, organizations, organizations), new OrganizationWriter(organizations, organizations, tenants));
    }

    private static TenantImplementationConfigurationProvider<TConfiguration> Implementation<TConfiguration>(SqlServerConfigurationGateway gateway)
        where TConfiguration : class, ITenantImplementationConfiguration, new()
        => new(
            NullLogger<TenantImplementationConfigurationProvider<TConfiguration>>.Instance, gateway, TenantDatabaseFixture.StoreName, TenantDatabaseFixture.Schema,
            typeof(TConfiguration).Name);

    private static GlobalTenantConfiguration Home() => new()
    {
        Id = Global,
        Slug = "home",
        IsActive = true,
        PrimaryColor = "#101010",
        SecondaryColor = "#202020",
        AccentColor = "#303030",
        BackgroundColor = "#404040",
        SurfaceColor = "#505050",
        OverlayColor = "#606060",
        SuccessColor = "#707070",
        WarningColor = "#808080",
        ErrorColor = "#909090",
        InfoColor = "#A0A0A0",
        TextMainColor = "#B0B0B0",
        TextMutedColor = "#C0C0C0",
        DarkModeDefault = true,
    };

    private sealed record TenantHost(
        TenantConfigurationProvider Tenants, OrganizationConfigurationProvider Organizations, TenantWriter Writer, OrganizationWriter OrganizationWriter);
}
