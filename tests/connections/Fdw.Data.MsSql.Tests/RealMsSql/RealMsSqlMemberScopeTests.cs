using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sqlite;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Pipelines;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// The lists of data sets, pipelines and connections are narrowed to an organization, a tenant or an app by the store, so the pages and the totals are those of the narrowed list
/// (FDW-9999). A connection moves from one organization to another under the same Id.
/// </summary>
public sealed class RealMsSqlMemberScopeTests(AppDatabaseFixture fixture) : IClassFixture<AppDatabaseFixture>
{
    [Theory]
    [InlineData("DataSet", "data.DataSet", "Simple")]
    [InlineData("Pipeline", "pipe.Pipeline", "Graph")]
    [InlineData("Connection", "conn.Connection", "Sqlite")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AListHoldsWhatItsScopeHoldsAndNothingElse(string kind, string table, string implementation)
    {
        var host = await Host();
        var (sales, finance) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var first = await Thing(table, kind, implementation, host.Tenant, sales);
        var second = await Thing(table, kind, implementation, host.Tenant, sales);
        var third = await Thing(table, kind, implementation, host.Tenant, finance);
        var tenantWide = await Thing(table, kind, implementation, host.Tenant, null);
        await Thing(table, kind, implementation, Guid.CreateVersion7(), null);
        await PutIn(host, kind, first);
        await PutIn(host, kind, tenantWide);
        var inApp = await host.Links.InApp(kind, host.App, TestContext.Current.CancellationToken);
        Succeeds(inApp);

        (await Listed(host, kind, Asking(MemberScope.OfOrganization(sales)))).ShouldBe([first, second], ignoreOrder: true);
        (await Listed(host, kind, Asking(MemberScope.OfTenant(host.Tenant)))).ShouldBe([first, second, third, tenantWide], ignoreOrder: true);
        (await Listed(host, kind, Asking(inApp.ShouldHaveSucceeded().ShouldNotBeNull()))).ShouldBe([first, tenantWide], ignoreOrder: true);
        (await Listed(host, kind, Asking(MemberScope.OfOrganization(sales)).Within(inApp.ShouldHaveSucceeded()))).ShouldBe([first]);
    }

    [Theory]
    [InlineData("DataSet", "data.DataSet", "Simple")]
    [InlineData("Pipeline", "pipe.Pipeline", "Graph")]
    [InlineData("Connection", "conn.Connection", "Sqlite")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APageOfANarrowedListCountsOnlyWhatIsInIt(string kind, string table, string implementation)
    {
        var host = await Host();
        var sales = Guid.CreateVersion7();
        for (var made = 0; made < 3; made++)
            await PutIn(host, kind, await Thing(table, kind, implementation, host.Tenant, sales));
        await Thing(table, kind, implementation, host.Tenant, null);
        var inApp = await host.Links.InApp(kind, host.App, TestContext.Current.CancellationToken);
        Succeeds(inApp);

        foreach (var scope in new[] { MemberScope.OfOrganization(sales), inApp.ShouldHaveSucceeded().ShouldNotBeNull() })
        {
            var page = await Page(host, kind, new DomainQuery(Asking(scope), null, 2, 2, includeTotal: true, null));

            page.Total.ShouldBe(3);
            page.HasMore.ShouldBeFalse();
            (await Ids(page)).ShouldHaveSingleItem();
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AConnectionMovesToAnotherOrganizationAndKeepsItsId()
    {
        var host = await Host();
        var (sales, finance) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var name = $"warehouse-{Guid.CreateVersion7():N}";
        Succeeds(await host.Connections.Save(Warehouse(name, sales), "Connection", "Sqlite", name, TestContext.Current.CancellationToken));
        var made = await Read(host, name);
        made.OrganizationId.ShouldBe(sales);

        var moved = Warehouse(name, finance);
        moved.Id = made.Id;
        Succeeds(await host.Connections.Update(moved, "Connection", "Sqlite", name, TestContext.Current.CancellationToken));

        var read = await Read(host, name);
        read.Id.ShouldBe(made.Id);
        read.OrganizationId.ShouldBe(finance);
        (await Listed(host, "Connection", Asking(MemberScope.OfOrganization(sales)))).ShouldBeEmpty();
        (await Listed(host, "Connection", Asking(MemberScope.OfOrganization(finance)))).ShouldBe([made.Id]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAppThatIsNotThereNarrowsNothingAndIsRefused()
    {
        var host = await Host();

        (await host.Links.InApp("DataSet", $"nothing-{Guid.CreateVersion7():N}", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    private static IFilterExpression Asking(IFilterNode condition) => default(IFilterExpression).Within(condition);

    private static SqliteConnectionConfiguration Warehouse(string name, Guid organization) => new()
    {
        Name = name,
        DataSource = "warehouse.db",
        Mode = "ReadWriteCreate",
        Cache = "Default",
        ForeignKeys = true,
        AuthenticationType = "None",
        SchemaDiscovery = "None",
        OrganizationId = organization,
    };

    private static async Task<IConnectionImplementationConfiguration> Read(ScopeHost host, string name)
    {
        var read = await host.Connections.Get(name, TestContext.Current.CancellationToken);
        Succeeds(read);
        return read.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    // A row of the domain's table, as a host writes it.
    private async Task<Guid> Thing(string table, string domain, string implementation, Guid tenant, Guid? organization)
    {
        var id = Guid.CreateVersion7();
        await fixture.Rows(
            $"INSERT {table} (Id, [Name], Domain, Implementation, TenantId, OrganizationId) VALUES (@id, @name, @domain, @implementation, @tenant, @organization);",
            ("@id", id), ("@name", $"thing-{id:N}"), ("@domain", domain), ("@implementation", implementation), ("@tenant", tenant),
            ("@organization", organization is { } owner ? owner : DBNull.Value));
        return id;
    }

    private static async Task PutIn(ScopeHost host, string kind, Guid id)
        => Succeeds(await RealMsSqlAppLinksTests.Attach(host.Gateway, host.Links, new AppLinkRequest(kind, id, $"thing-{id:N}"), host.App));

    private static async Task<Guid[]> Listed(ScopeHost host, string kind, IFilterExpression asked)
    {
        var page = await Page(host, kind, new DomainQuery(asked, null, 0, 10, includeTotal: true, null));
        var ids = await Ids(page);
        page.Total.ShouldBe(ids.Length);
        return ids;
    }

    private static async Task<Guid[]> Ids(ConfigurationPage<DomainConfiguration> page)
    {
        var ids = new List<Guid>();
        await foreach (var row in page.Items.WithCancellation(TestContext.Current.CancellationToken))
            ids.Add(row.Id);

        Succeeds(page.Outcome);
        return [.. ids];
    }

    private static async Task<ConfigurationPage<DomainConfiguration>> Page(ScopeHost host, string kind, DomainQuery query)
    {
        var page = await host.Lists[kind](query);
        Succeeds(page);
        return page.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    // The three domains and the app links over the scratch database, for a person of a new tenant that has one new app.
    private async Task<ScopeHost> Host()
    {
        fixture.RequireDatabase();
        var tenant = Guid.CreateVersion7();
        const string store = AppDatabaseFixture.StoreName;
        var gateway = new SqlServerConfigurationGateway(await fixture.Store(), fixture.Open) { KeepsSingleStatements = true };
        var apps = new AppConfigurationProvider(NullLogger<AppConfigurationProvider>.Instance, gateway, store, AppDatabaseFixture.Schema, "App", "AppResource");
        apps.Register("DataPortal", new AppImplementationConfigurationProvider(
            NullLogger<AppImplementationConfigurationProvider>.Instance, gateway, store, AppDatabaseFixture.Schema, "AppConfiguration"));

        var person = new Mock<IAuthenticationContext>();
        person.Setup(p => p.IsAuthenticated).Returns(true);
        person.Setup(p => p.ActiveTenantId).Returns(tenant);
        var caller = new Mock<IAuthenticationContextAccessor>();
        caller.Setup(c => c.Current).Returns(person.Object);
        var links = new AppLinks(apps, gateway, new AppLinkTables(store, AppDatabaseFixture.Schema, "AppResource", "TenantApp"), caller.Object, NullLogger<AppLinks>.Instance);

        var writer = new Mock<IDescriptionWriter>();
        writer
            .Setup(w => w.Describe(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var queries = new Mock<IDescriptionQueries>();
        queries
            .Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<Guid, string>>.Succeeded(new Dictionary<Guid, string>()));

        var connections = new ConnectionConfigurationProvider(
            NullLogger<ConnectionConfigurationProvider>.Instance, gateway, store, "conn", "Connection", new Lazy<Fdw.Services.Configuration.IConfigurationPlacement>(() => new Fdw.Services.Configuration.UnavailablePlacement()), writer.Object, queries.Object, links,
            new Lazy<IConnectionPurposeGate>(ScopedDomains.AnsweringPurposes));
        connections.Register("Sqlite", new SqliteSettings(gateway));
        IDomainRecordProvider<DomainConfiguration> dataSets = new DataSetConfigurationProvider(
            NullLogger<DataSetConfigurationProvider>.Instance, gateway, store, "data", "DataSet", new UnavailablePlacement(), writer.Object, Mock.Of<IDescriptionReader>(),
            queries.Object, Mock.Of<ITransformationAttachmentProvider>(),
            new Lazy<IDataStoreConfigurationProvider>(() => Mock.Of<IDataStoreConfigurationProvider>()), links);
        IDomainRecordProvider<DomainConfiguration> pipelines = new PipelineServiceConfigurationProvider(
            NullLogger<PipelineServiceConfigurationProvider>.Instance, gateway, store, "pipe", "Pipeline", new UnavailablePlacement(), writer.Object, Mock.Of<IDescriptionReader>(),
            queries.Object, [], links,
            Mock.Of<Fdw.Services.Pipelines.IPipelineChangeRight>(right =>
                right.MayCreate(It.IsAny<Fdw.Services.Configuration.IConfigurationPlacement>(), It.IsAny<Fdw.Services.Configuration.PlacementRequest>(), It.IsAny<System.Threading.CancellationToken>())
                    == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())
                && right.MayChange(It.IsAny<System.Guid>(), It.IsAny<string>(), It.IsAny<System.Collections.Generic.IReadOnlyCollection<string?>>(), It.IsAny<System.Threading.CancellationToken>())
                    == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())));

        var app = $"scope-{Guid.CreateVersion7():N}";
        Succeeds(await apps.Save(
            new AppImplementationConfiguration
            {
                Name = app,
                Slug = app,
                DisplayName = "Scope",
                Services = [new AppServiceConfiguration { ServiceName = "DataSet", Ordinal = 0 }],
            },
            "App", "DataPortal", app, TestContext.Current.CancellationToken));
        await fixture.Rows(
            "INSERT app.TenantApp (Id, TenantId, AppId) SELECT NEWID(), @tenant, Id FROM app.App WHERE [Name] = @app AND IsCurrent = 1;", ("@tenant", tenant), ("@app", app));

        return new ScopeHost(
            tenant, app, gateway, links, connections,
            new Dictionary<string, Func<DomainQuery, Task<Result<ConfigurationPage<DomainConfiguration>>>>>(StringComparer.Ordinal)
            {
                ["DataSet"] = query => dataSets.Get(query, TestContext.Current.CancellationToken),
                ["Pipeline"] = query => pipelines.Get(query, TestContext.Current.CancellationToken),
                ["Connection"] = async query => PlainRecords.Of(await connections.Get(query, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken),
            });
    }

    private static void Succeeds(Result result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    private static void Succeeds<T>(Result<T> result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));

    private sealed record ScopeHost(
        Guid Tenant, string App, SqlServerConfigurationGateway Gateway, AppLinks Links, ConnectionConfigurationProvider Connections,
        IReadOnlyDictionary<string, Func<DomainQuery, Task<Result<ConfigurationPage<DomainConfiguration>>>>> Lists);

    private sealed class SqliteSettings(IConfigurationGatewayProvider gateways)
        : ImplementationProviderBase<SqliteConnectionConfiguration, IConnectionImplementationConfiguration>(
            NullLogger<SqliteSettings>.Instance, gateways, AppDatabaseFixture.StoreName, "conn", "SqliteConnectionConfiguration");
}
