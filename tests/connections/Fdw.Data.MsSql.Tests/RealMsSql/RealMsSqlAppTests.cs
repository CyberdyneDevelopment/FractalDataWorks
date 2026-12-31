using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Apps;
using Fdw.Services.Apps.Configuration;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>An app saves, reads back and is refused on a real SQL Server (FDW-9993).</summary>
public sealed class RealMsSqlAppTests(AppDatabaseFixture fixture) : IClassFixture<AppDatabaseFixture>
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task SavesAndReadsBackWithItsServicesInOrder()
    {
        var app = App("Workspace", "Connection", "DataSet", "Tag");

        Succeeds(await Save(await Provider(), app));

        var copy = await Read(app.Name);
        copy.Id.ShouldBe(app.Id);
        copy.Slug.ShouldBe(app.Slug);
        copy.DisplayName.ShouldBe("Orders");
        copy.Implementation.ShouldBe("DataPortal");
        Services(copy).ShouldBe(["Workspace", "Connection", "DataSet", "Tag"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TakingAServiceOutKeepsTheRest()
    {
        var app = App("Workspace", "Connection", "DataSet");
        Succeeds(await Save(await Provider(), app));
        var changed = await Read(app.Name);
        changed.Services = [.. changed.Services.Where(service => service.ServiceName != "Connection")];

        Succeeds(await Save(await Provider(), (AppImplementationConfiguration)changed));

        var copy = await Read(app.Name);
        copy.Id.ShouldBe(app.Id);
        Services(copy).ShouldBe(["Workspace", "DataSet"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ChangesItsOwnSlug()
    {
        var app = App("DataSet");
        Succeeds(await Save(await Provider(), app));
        var changed = (AppImplementationConfiguration)await Read(app.Name);
        changed.Slug = $"moved-{Guid.CreateVersion7():N}";

        Succeeds(await Save(await Provider(), changed));

        (await Read(app.Name)).Slug.ShouldBe(changed.Slug);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task RefusesTheSlugOfAnotherAppAndSaysWhichSlug()
    {
        var first = App("DataSet");
        Succeeds(await Save(await Provider(), first));
        var second = App("DataSet");
        second.Slug = first.Slug;

        var saved = await Save(await Provider(), second);

        saved.IsFailure.ShouldBeTrue();
        Text(saved).ShouldContain($"the app '{first.Name}' has the slug '{first.Slug}'");
        (await fixture.Rows("SELECT RowId FROM app.App WHERE [Name] = @name", ("@name", second.Name))).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task IsFoundByItsNameOrItsSlug()
    {
        var app = App("DataSet");
        app.Name = $"Orders {Guid.CreateVersion7():N}";
        Succeeds(await Save(await Provider(), app));

        (await Read(app.Name)).Id.ShouldBe(app.Id);
        (await Read(app.Slug)).Id.ShouldBe(app.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task RefusesANameOrASlugThatAlreadyFindsAnotherApp(bool byName)
    {
        var first = App("DataSet");
        if (byName)
            first.Slug = $"moved-{Guid.CreateVersion7():N}";
        else
            first.Name = $"Orders {Guid.CreateVersion7():N}";
        Succeeds(await Save(await Provider(), first));
        var second = App("DataSet");
        if (byName)
            second.Slug = first.Name;
        else
            second.Name = first.Slug;

        var saved = await Save(await Provider(), second);

        saved.IsFailure.ShouldBeTrue();
        Text(saved).ShouldContain($"already finds the app '{first.Name}'");
        (await fixture.Rows("SELECT RowId FROM app.App WHERE [Name] = @name", ("@name", second.Name))).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task WritesNothingForAnAppItsValidatorRefuses()
    {
        var app = App("DataSet", "Payroll");

        var saved = await Save(await Provider(), app);

        saved.IsFailure.ShouldBeTrue();
        Text(saved).ShouldContain("'Payroll' is not a service an app can be made of");
        (await fixture.Rows("SELECT RowId FROM app.App WHERE [Name] = @name", ("@name", app.Name))).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASlugIsUniqueInItsTenantAndFreeInAnother()
    {
        fixture.RequireDatabase();
        var tenant = Guid.CreateVersion7();
        var slug = $"shared-{Guid.CreateVersion7():N}";

        await Insert(tenant, slug);
        await Insert(Guid.CreateVersion7(), slug);

        // What refuses it when two writes pass the provider's check at the same moment.
        (await Should.ThrowAsync<SqlException>(() => Insert(tenant, slug))).Message.ShouldContain("UX_App_Slug_Tenant_Current");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAppIsReadOnlyInItsTenant()
    {
        var own = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var app = App("Workspace", "DataSet");
        Succeeds(await Save(await Provider(own), app));
        var member = Guid.CreateVersion7();
        var outsider = Guid.CreateVersion7();
        await fixture.Rows(
            "IF USER_ID(N'app_reader') IS NULL BEGIN CREATE USER app_reader WITHOUT LOGIN; GRANT SELECT ON SCHEMA::app TO app_reader; END; "
            + "INSERT tenant.UserTenantsConfiguration (UserId, TenantId, UserTenantsId) VALUES (@member, @own, NEWID()), (@outsider, @other, NEWID());",
            ("@member", member), ("@outsider", outsider), ("@own", own), ("@other", other));

        (await RowsSeenBy(member, own, app.Name)).ShouldBe([1, 1, 2]);
        (await RowsSeenBy(outsider, other, app.Name)).ShouldBe([0, 0, 0]);
    }

    // The rows of the app's three tables a database user under the policy sees, signed in as a person in a tenant.
    private async Task<int[]> RowsSeenBy(Guid user, Guid tenant, string name)
    {
        var seen = await fixture.Rows(
            // The app's rows are noted before the policy applies, so a child table is counted on its own policy and not through its parent's.
            "DECLARE @configuration TABLE (RowId INT); INSERT @configuration SELECT c.RowId FROM app.AppConfiguration c JOIN app.App a ON a.RowId = c.AppRowId WHERE a.[Name] = @name; "
            + "EXEC sys.sp_set_session_context N'UserId', @user; EXEC sys.sp_set_session_context N'TenantId', @tenant; EXECUTE AS USER = N'app_reader'; "
            + "SELECT (SELECT COUNT(*) FROM app.App a WHERE a.[Name] = @name) AS Apps, "
            + "(SELECT COUNT(*) FROM app.AppConfiguration c WHERE c.RowId IN (SELECT RowId FROM @configuration)) AS Configurations, "
            + "(SELECT COUNT(*) FROM app.AppService s WHERE s.AppConfigurationRowId IN (SELECT RowId FROM @configuration)) AS Services;",
            ("@user", user), ("@tenant", tenant), ("@name", name));
        var row = seen.ShouldHaveSingleItem();
        return [(int)row["Apps"]!, (int)row["Configurations"]!, (int)row["Services"]!];
    }

    private async Task Insert(Guid tenant, string slug)
        => await fixture.Rows(
            "INSERT app.App (Id, [Name], Domain, Implementation, Slug, TenantId) VALUES (NEWID(), CAST(NEWID() AS VARCHAR(36)), 'App', 'DataPortal', @slug, @tenant);",
            ("@slug", slug), ("@tenant", tenant));

    // A refusal says why in its messages, so a failed assertion prints all of them.
    private static void Succeeds(Result result) => result.IsSuccess.ShouldBeTrue(Text(result));

    private static string Text(Result result) => string.Join(" | ", result.Messages.Select(message => message.Message));

    private static string[] Services(IAppImplementationConfiguration app)
        => [.. app.Services.OrderBy(service => service.Ordinal).Select(service => service.ServiceName)];

    private static Task<Result> Save(AppConfigurationProvider apps, AppImplementationConfiguration app)
        => apps.Save(app, "App", "DataPortal", app.Name, TestContext.Current.CancellationToken);

    private async Task<IAppImplementationConfiguration> Read(string name)
    {
        var read = await (await Provider()).Get(name, TestContext.Current.CancellationToken);
        read.IsSuccess.ShouldBeTrue(string.Join(" | ", read.Messages.Select(message => message.Message)));
        return read.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    private static AppImplementationConfiguration App(params string[] services)
    {
        var name = $"orders-{Guid.CreateVersion7():N}";
        return new AppImplementationConfiguration
        {
            Name = name,
            Slug = name,
            DisplayName = "Orders",
            Services = [.. services.Select((service, place) => new AppServiceConfiguration { ServiceName = service, Ordinal = place })],
        };
    }

    private async Task<AppConfigurationProvider> Provider(Guid? tenant = null)
    {
        fixture.RequireDatabase();
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), tenant is { } id ? () => fixture.OpenIn(id) : fixture.Open);
        var apps = new AppConfigurationProvider(
            NullLogger<AppConfigurationProvider>.Instance, gateway, AppDatabaseFixture.StoreName, AppDatabaseFixture.Schema, "App", "AppResource");
        apps.Register("DataPortal", new AppImplementationConfigurationProvider(
            NullLogger<AppImplementationConfigurationProvider>.Instance, gateway, AppDatabaseFixture.StoreName, AppDatabaseFixture.Schema, "AppConfiguration"));
        return apps;
    }
}
