using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Apps;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The things in an app are kept, read back and taken out on a real SQL Server, also in the unit that deletes one (FDW-10000).</summary>
public sealed class RealMsSqlAppLinksTests(AppDatabaseFixture fixture) : IClassFixture<AppDatabaseFixture>
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AThingInTwoAppsStaysInOneWhenItIsTakenOutOfTheOther()
    {
        var host = await Host();
        var orders = Thing("DataSet");
        await PutIn(host, orders, host.First, host.Second);
        (await In(host, orders)).ShouldBe([host.First, host.Second], ignoreOrder: true);

        Succeeds(await host.Links.Detach(orders, host.First, TestContext.Current.CancellationToken));

        (await In(host, orders)).ShouldBe([host.Second]);
        (await Members(host, "DataSet", host.First)).ShouldBeEmpty();
        (await Members(host, "DataSet", host.Second)).ShouldBe([orders.Id]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAppListsOneKindAtATime()
    {
        var host = await Host();
        var orders = Thing("DataSet");
        var load = Thing("Pipeline");
        var warehouse = Thing("Connection");
        await PutIn(host, orders, host.First);
        await PutIn(host, load, host.First);
        await PutIn(host, warehouse, host.First);

        (await Members(host, "DataSet", host.First)).ShouldBe([orders.Id]);
        (await Members(host, "Pipeline", host.First)).ShouldBe([load.Id]);
        (await Members(host, "Connection", host.First)).ShouldBe([warehouse.Id]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAppTheTenantDoesNotHaveTakesNothing()
    {
        var host = await Host();
        var orders = Thing("DataSet");
        Succeeds(await host.Access.SetForTenant(host.Tenant, host.Second, false, TestContext.Current.CancellationToken));

        (await Attach(host.Gateway, host.Links, orders, host.Second)).IsFailure.ShouldBeTrue();

        (await In(host, orders)).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeleteTakesAThingOutOfEveryAppOnlyWhenItCommits()
    {
        var host = await Host();
        var orders = Thing("DataSet");
        var kept = Thing("DataSet");
        await PutIn(host, orders, host.First, host.Second);
        await PutIn(host, kept, host.First);

        await Released(host, orders, commits: false);
        (await In(host, orders)).ShouldBe([host.First, host.Second], ignoreOrder: true);

        await Released(host, orders, commits: true);
        (await In(host, orders)).ShouldBeEmpty();
        (await Members(host, "DataSet", host.First)).ShouldBe([kept.Id]);
        (await In(host, kept)).ShouldBe([host.First]);

        // A thing that is in no app is deleted too.
        await Released(host, Thing("DataSet"), commits: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADeletedAppHoldsNothing()
    {
        var host = await Host();
        var orders = Thing("DataSet");
        await PutIn(host, orders, host.First, host.Second);
        var app = await host.Apps.Get(host.First, TestContext.Current.CancellationToken);
        Succeeds(app);

        Succeeds(await host.Apps.Delete(app.ShouldHaveSucceeded().ShouldNotBeNull().Id, TestContext.Current.CancellationToken));

        (await In(host, orders)).ShouldBe([host.Second]);
        (await fixture.Rows("SELECT Id FROM app.AppResource WHERE AppId = @app AND IsCurrent = 1 AND IsDeleted = 0;", ("@app", app.ShouldHaveSucceeded().Id))).ShouldBeEmpty();
    }

    private static AppLinkRequest Thing(string kind) => new(kind, Guid.CreateVersion7(), $"thing-{Guid.CreateVersion7():N}");

    private static async Task PutIn(AppHost host, AppLinkRequest thing, params string[] apps)
    {
        foreach (var app in apps)
            Succeeds(await Attach(host.Gateway, host.Links, thing, app));
    }

    // Puts a thing in an app in a unit of its own, which is kept only when the link is taken.
    internal static async Task<Result> Attach(IConfigurationGateway gateway, AppLinks links, AppLinkRequest thing, string app)
    {
        var begun = await ConfigurationWriteScope.Begin(gateway, AppDatabaseFixture.StoreName, NullLogger<RealMsSqlAppLinksTests>.Instance, TestContext.Current.CancellationToken);
        await using var unit = begun.ShouldHaveSucceeded().ShouldNotBeNull();

        var attached = await links.Attach(thing, app, unit, TestContext.Current.CancellationToken);
        if (attached.IsSuccess)
            Succeeds(await unit.Commit(TestContext.Current.CancellationToken));
        else
            await unit.Rollback(TestContext.Current.CancellationToken);

        return attached;
    }

    private static async Task<string[]> In(AppHost host, AppLinkRequest thing)
    {
        var listed = await host.Links.AppsOf(thing, TestContext.Current.CancellationToken);
        Succeeds(listed);
        return [.. listed.ShouldHaveSucceeded().ShouldNotBeNull().Select(link => link.App)];
    }

    private static async Task<Guid[]> Members(AppHost host, string kind, string app)
    {
        var listed = await host.Links.MembersOf(kind, app, TestContext.Current.CancellationToken);
        Succeeds(listed);
        return [.. listed.ShouldHaveSucceeded().ShouldNotBeNull()];
    }

    // What the delete of a member does with its links, in a unit that is kept or is not.
    private static async Task Released(AppHost host, AppLinkRequest thing, bool commits)
    {
        var begun = await ConfigurationWriteScope.Begin(host.Gateway, AppDatabaseFixture.StoreName, NullLogger<RealMsSqlAppLinksTests>.Instance, TestContext.Current.CancellationToken);
        await using var unit = begun.ShouldHaveSucceeded().ShouldNotBeNull();
        Succeeds(await host.Links.Release(thing, unit, TestContext.Current.CancellationToken));
        if (commits)
            Succeeds(await unit.Commit(TestContext.Current.CancellationToken));
        else
            await unit.Rollback(TestContext.Current.CancellationToken);
    }

    // The links over the scratch database, for a person of a new tenant that has two new apps.
    private async Task<AppHost> Host()
    {
        fixture.RequireDatabase();
        var tenant = Guid.CreateVersion7();
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), fixture.Open) { KeepsSingleStatements = true };
        var apps = new AppConfigurationProvider(
            NullLogger<AppConfigurationProvider>.Instance, gateway, AppDatabaseFixture.StoreName, AppDatabaseFixture.Schema, "App", "AppResource");
        apps.Register("DataPortal", new AppImplementationConfigurationProvider(
            NullLogger<AppImplementationConfigurationProvider>.Instance, gateway, AppDatabaseFixture.StoreName, AppDatabaseFixture.Schema, "AppConfiguration"));

        var person = new Mock<IAuthenticationContext>();
        person.Setup(p => p.IsAuthenticated).Returns(true);
        person.Setup(p => p.ActiveTenantId).Returns(tenant);
        var caller = new Mock<IAuthenticationContextAccessor>();
        caller.Setup(c => c.Current).Returns(person.Object);
        var authority = new Mock<Fdw.Services.Authorization.Abstractions.IScopeAuthority>();
        authority.Setup(a => a.May(It.IsAny<string>(), It.IsAny<Fdw.Services.Authorization.Abstractions.ThingScope>(), It.IsAny<System.Threading.CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var access = new AppAccessProvider(
            apps, gateway, new AppAccessTables(AppDatabaseFixture.StoreName, AppDatabaseFixture.Schema, "TenantApp", "OrganizationAppRemoval"), authority.Object,
            Mock.Of<Fdw.Services.Authorization.Abstractions.IOrganizationScope>(), caller.Object, NullLogger<AppAccessProvider>.Instance);

        var host = new AppHost(
            tenant, gateway, apps, access,
            new AppLinks(apps, gateway, new AppLinkTables(AppDatabaseFixture.StoreName, AppDatabaseFixture.Schema, "AppResource", "TenantApp"), caller.Object, NullLogger<AppLinks>.Instance),
            await Saved(apps), await Saved(apps));
        Succeeds(await access.SetForTenant(tenant, host.First, true, TestContext.Current.CancellationToken));
        Succeeds(await access.SetForTenant(tenant, host.Second, true, TestContext.Current.CancellationToken));
        return host;
    }

    private static async Task<string> Saved(AppConfigurationProvider apps)
    {
        var name = $"links-{Guid.CreateVersion7():N}";
        Succeeds(await apps.Save(
            new AppImplementationConfiguration
            {
                Name = name,
                Slug = name,
                DisplayName = "Links",
                Services = [new AppServiceConfiguration { ServiceName = "DataSet", Ordinal = 0 }],
            },
            "App", "DataPortal", name, TestContext.Current.CancellationToken));
        return name;
    }

    private static void Succeeds(Result result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    private static void Succeeds<T>(Result<T> result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    private sealed record AppHost(
        Guid Tenant, SqlServerConfigurationGateway Gateway, AppConfigurationProvider Apps, AppAccessProvider Access, AppLinks Links, string First, string Second);
}
