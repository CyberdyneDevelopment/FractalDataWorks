using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Options;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Tests.Workspaces;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>A provider limited to a workspace or an app reads and writes inside it and nowhere else (FDW-10411).</summary>
public sealed class RealMsSqlLinkedScopeTests(ScopedDomainsFixture fixture) : IClassFixture<ScopedDomainsFixture>
{
    private const string Sales = "Sales";
    private const string Finance = "Finance";

    private readonly Guid _tenant = Guid.CreateVersion7();
    private readonly Guid _person = Guid.CreateVersion7();
    private readonly Guid _sales = Guid.CreateVersion7();
    private readonly Guid _finance = Guid.CreateVersion7();
    private readonly Mock<IWorkspaceAccessPolicy> _access = new();

    [Theory]
    [InlineData("Workspace", "DataSet")]
    [InlineData("Workspace", "Pipeline")]
    [InlineData("Workspace", "Connection")]
    [InlineData("App", "DataSet")]
    [InlineData("App", "Pipeline")]
    [InlineData("App", "Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ReadsAnswerTheMembersOfTheScopeOnly(string holder, string kind)
    {
        var domain = await Domain(holder, kind);
        var inside = await domain.Make(null);
        var elsewhere = await domain.Make(null);
        var nowhere = await domain.Make(null);
        await Link(holder, _sales, kind, inside.Id);
        await Link(holder, _finance, kind, elsewhere.Id);
        Succeeds(await domain.Limit(Scope(holder, PlatformMembers.LeftOut)));

        (await domain.Find(inside.Name)).ShouldBe(inside.Id);
        (await domain.Find(inside.Id)).ShouldBe(inside.Id);
        foreach (var (id, name) in new[] { elsewhere, nowhere })
        {
            (await domain.Find(name)).ShouldBeNull();
            (await domain.Find(id)).ShouldBeNull();
        }

        var (ids, total) = await domain.List();
        ids.ShouldBe([inside.Id]);
        total.ShouldBe(1);
    }

    [Theory]
    [InlineData("Workspace", "DataSet")]
    [InlineData("Workspace", "Pipeline")]
    [InlineData("Workspace", "Connection")]
    [InlineData("App", "DataSet")]
    [InlineData("App", "Pipeline")]
    [InlineData("App", "Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task PlatformWideMembersAreReadWhenTheScopeIncludesThemAndAreNeverWritten(string holder, string kind)
    {
        var domain = await Domain(holder, kind);
        var inside = await domain.Make(null);
        var elsewhere = await domain.Make(null);
        await Link(holder, _sales, kind, inside.Id);
        var platform = await ScopedDomains.Of(
            fixture, kind, PlatformTenants.DefaultTenant, ScopedDomains.Answering<IConfigurationPlacement>(), ScopedDomains.Answering<IConfigurationAppLinks>());
        var shared = await platform.Make(null);
        Succeeds(await domain.Limit(Scope(holder, PlatformMembers.Included)));

        (await domain.Find(shared.Name)).ShouldBe(shared.Id);
        var (ids, _) = await domain.List();
        ids.ShouldContain(inside.Id);
        ids.ShouldContain(shared.Id);
        ids.ShouldNotContain(elsewhere.Id);

        await ChangesNothing(kind, () => domain.Update(shared.Id, shared.Name, null));
        await ChangesNothing(kind, () => domain.Delete(shared.Id));
        await ChangesNothing(kind, () => domain.Delete(shared.Name));
    }

    [Theory]
    [InlineData("Workspace", "DataSet")]
    [InlineData("Workspace", "Pipeline")]
    [InlineData("Workspace", "Connection")]
    [InlineData("App", "DataSet")]
    [InlineData("App", "Pipeline")]
    [InlineData("App", "Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWriteOfAMemberOutsideTheScopeChangesNothing(string holder, string kind)
    {
        var domain = await Domain(holder, kind);
        var elsewhere = await domain.Make(null);
        await Link(holder, _finance, kind, elsewhere.Id);
        Succeeds(await domain.Limit(Scope(holder, PlatformMembers.LeftOut)));

        await ChangesNothing(kind, () => domain.Update(elsewhere.Id, elsewhere.Name, null));
        await ChangesNothing(kind, () => domain.Update(elsewhere.Id, $"renamed-{Guid.CreateVersion7():N}", null));
        await ChangesNothing(kind, () => domain.Save(elsewhere.Name, null));
        await ChangesNothing(kind, () => domain.Create(elsewhere.Name, null));
        await ChangesNothing(kind, () => domain.Delete(elsewhere.Id));
        await ChangesNothing(kind, () => domain.Delete(elsewhere.Name));
    }

    [Theory]
    [InlineData("Workspace", "DataSet")]
    [InlineData("Workspace", "Pipeline")]
    [InlineData("Workspace", "Connection")]
    [InlineData("App", "DataSet")]
    [InlineData("App", "Pipeline")]
    [InlineData("App", "Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMemberIsMadeChangedAndDeletedInsideTheScope(string holder, string kind)
    {
        var domain = await Domain(holder, kind);
        Succeeds(await domain.Limit(Scope(holder, PlatformMembers.LeftOut)));
        var name = $"made-{Guid.CreateVersion7():N}";

        Succeeds(await domain.Create(name, null));
        var made = (await domain.Find(name)).ShouldNotBeNull();
        (await Holders(holder, kind, made)).ShouldBe([_sales]);

        Succeeds(await domain.Update(made, name, null));
        Succeeds(await domain.Save(name, null));
        (await domain.Find(name)).ShouldBe(made);
        (await Holders(holder, kind, made)).ShouldBe([_sales]);

        Succeeds(await domain.Delete(name));
        (await domain.Find(name)).ShouldBeNull();
        (await Holders(holder, kind, made)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Workspace", "DataSet")]
    [InlineData("Workspace", "Pipeline")]
    [InlineData("Workspace", "Connection")]
    [InlineData("App", "DataSet")]
    [InlineData("App", "Pipeline")]
    [InlineData("App", "Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AMemberThatCannotBePutInTheScopeIsNotMade(string holder, string kind)
    {
        var domain = await Domain(holder, kind);
        Succeeds(await domain.Limit(Scope(holder, PlatformMembers.LeftOut)));
        Allows(view: true, write: false);
        await fixture.Rows("UPDATE app.TenantApp SET IsCurrent = 0, IsDeleted = 1 WHERE AppId = @app", ("@app", _sales));

        await ChangesNothing(kind, () => domain.Create($"made-{Guid.CreateVersion7():N}", null));
        await ChangesNothing(kind, () => domain.Save($"made-{Guid.CreateVersion7():N}", null));
    }

    [Theory]
    [InlineData("DataSet")]
    [InlineData("Pipeline")]
    [InlineData("Connection")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACallerWhoMayNotViewTheWorkspaceGetsNoProvider(string kind)
    {
        var domain = await Domain("Workspace", kind);
        Allows(view: false, write: true);

        (await domain.Limit(Scope("Workspace", PlatformMembers.Included))).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADataSetThatStatesItsWorkspaceIsMadeOnlyInThatWorkspacesScope()
    {
        var elsewhere = await Domain("Workspace", "DataSet", new DataSetOwner(DataOptionOwnerKinds.Workspace.Name, _finance));
        Succeeds(await elsewhere.Limit(Scope("Workspace", PlatformMembers.LeftOut)));
        await ChangesNothing("DataSet", () => elsewhere.Create($"made-{Guid.CreateVersion7():N}", null));

        var inside = await Domain("Workspace", "DataSet", new DataSetOwner(DataOptionOwnerKinds.Workspace.Name, _sales));
        Succeeds(await inside.Limit(Scope("Workspace", PlatformMembers.LeftOut)));
        var name = $"made-{Guid.CreateVersion7():N}";
        Succeeds(await inside.Create(name, null));
        (await Holders("Workspace", "DataSet", (await inside.Find(name)).ShouldNotBeNull())).ShouldBe([_sales]);
    }

    private static ConfigurationScopeBase Scope(string holder, PlatformMembers platformMembers)
        => Of<ConfigurationScopeBase>(holder, () => new WorkspaceScope(Sales, platformMembers, null), () => new AppScope(Sales, platformMembers, null));

    private static T Of<T>(string holder, Func<T> workspace, Func<T> app) => holder switch
    {
        "Workspace" => workspace(),
        "App" => app(),
        _ => throw new ArgumentOutOfRangeException(nameof(holder), holder, null),
    };

    private Task ChangesNothing(string kind, Func<Task<IGenericResult>> write) => ScopedDomains.ChangesNothing(fixture, kind, write);

    // A workspace holds the thing by a link that does not own it.
    private async Task Link(string holder, Guid id, string kind, Guid member)
        => await fixture.Rows(
            Of(
                holder,
                () => "INSERT INTO workspace.WorkspaceResource (Id, [Name], ResourceType, ResourceId, Relationship, AddedByUserId, TenantId, WorkspaceConfigurationId) "
                    + "VALUES (NEWID(), 'Linked', @kind, @member, 'Uses', NEWID(), @tenant, @holder)",
                () => "INSERT INTO app.AppResource (Id, AppId, ResourceType, ResourceId, TenantId) VALUES (NEWID(), @holder, @kind, @member, @tenant)"),
            ("@holder", id), ("@kind", kind), ("@member", member), ("@tenant", _tenant));

    private async Task<Guid[]> Holders(string holder, string kind, Guid member)
    {
        var rows = await fixture.Rows(
            Of(
                holder,
                () => "SELECT WorkspaceConfigurationId AS Holder FROM workspace.WorkspaceResource WHERE Relationship = 'Owns'",
                () => "SELECT AppId AS Holder FROM app.AppResource WHERE 1 = 1")
            + " AND ResourceType = @kind AND ResourceId = @member AND IsCurrent = 1 AND IsDeleted = 0",
            ("@kind", kind), ("@member", member));
        return [.. rows.Select(row => (Guid)row["Holder"]!)];
    }

    private void Allows(bool view, bool write)
    {
        _access.Setup(access => access.MayView(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(Answer(view));
        _access.Setup(access => access.MayWrite(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(Answer(write));
        _access.Setup(access => access.MayViewItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Answer(view));
        _access.Setup(access => access.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Answer(write));
        _access.Setup(access => access.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Answer(write));
    }

    private static IGenericResult Answer(bool allowed) => allowed ? GenericResult.Success() : GenericResult.Failure(new GenericMessage("the caller may not"));

    // One domain whose links are real, for a person of a tenant that has two workspaces and two apps.
    private async Task<IScopedDomain> Domain(string holder, string kind, DataSetOwner? owner = null)
    {
        fixture.RequireDatabase();
        Allows(view: true, write: true);
        await Of(holder, Workspaces, Apps);
        return await ScopedDomains.Of(fixture, kind, _tenant, Placement(), await Links(), owner);
    }

    private async Task Workspaces()
    {
        foreach (var (id, name) in new[] { (_sales, Sales), (_finance, Finance) })
        {
            await fixture.Rows(
                "IF NOT EXISTS (SELECT 1 FROM workspace.Workspace WHERE Id = @id) BEGIN "
                + "INSERT INTO workspace.Workspace (Id, [Name], Domain, Implementation, TenantId) VALUES (@id, @name, 'Workspace', 'Workspace', @tenant); "
                + "INSERT INTO workspace.WorkspaceConfiguration (Id, WorkspaceRowId, HoldsDevelopmentWork, AcceptsPromotions, IsPersonal, Status, Visibility, JoinPolicy, OwnerUserId, OrganizationId, TenantId) "
                + "VALUES (@id, SCOPE_IDENTITY(), 0, 1, 0, 'Active', 'Private', 'Closed', @person, NEWID(), @tenant); "
                + "INSERT INTO workspace.WorkspaceItemType (Id, [Name], WorkspaceConfigurationId, TenantId) "
                + "SELECT NEWID(), held.[Name], @id, @tenant FROM (VALUES ('Connection'), ('DataSet'), ('Pipeline')) held ([Name]); END",
                ("@id", id), ("@name", name), ("@person", _person), ("@tenant", _tenant));
        }
    }

    private async Task Apps()
    {
        foreach (var id in new[] { _sales, _finance })
            await fixture.Rows("INSERT INTO app.TenantApp (Id, AppId, TenantId) VALUES (NEWID(), @app, @tenant)", ("@app", id), ("@tenant", _tenant));
    }

    private IAuthenticationContextAccessor Caller()
    {
        var person = new Mock<IAuthenticationContext>();
        person.Setup(p => p.IsAuthenticated).Returns(true);
        person.Setup(p => p.ActiveTenantId).Returns(_tenant);
        person.Setup(p => p.UserId).Returns(_person.ToString("D"));
        var caller = new Mock<IAuthenticationContextAccessor>();
        caller.SetupProperty(c => c.Current, person.Object);
        return caller.Object;
    }

    // Nothing is placed by default, so a link is there because the scope made it.
    private NothingPlacedByDefault Placement()
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        foreach (var (id, name) in new[] { (_sales, Sales), (_finance, Finance) })
        {
            workspaces.Setup(w => w.Get(name, It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(new WorkspaceConfiguration { Id = id, Name = name, Implementation = "Workspace" }.WithDataContents()));
        }

        var services = new ServiceCollection();
        services.AddSingleton(workspaces.Object);
        services.AddSingleton(_access.Object);
        return new NothingPlacedByDefault(new DefaultWorkspacePlacement(
            Caller(), services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), ScopedDomainsFixture.StoreName, "workspace", "tenant",
            NullLogger<DefaultWorkspacePlacement>.Instance));
    }

    private async Task<AppLinks> Links()
    {
        var apps = new Mock<IAppConfigurationProvider>();
        foreach (var (id, name) in new[] { (_sales, Sales), (_finance, Finance) })
        {
            apps.Setup(a => a.Get(name, It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<IAppImplementationConfiguration>.Success(new AppImplementationConfiguration { Id = id, Name = name, Slug = name }));
        }

        return new AppLinks(
            apps.Object, new SqlServerConfigurationGateway(await fixture.Store(), () => fixture.OpenIn(_tenant)),
            new AppLinkTables(ScopedDomainsFixture.StoreName, "app", "AppResource", "TenantApp"), Caller(), NullLogger<AppLinks>.Instance);
    }

    private static void Succeeds(IGenericResult result)
        => result.IsSuccess.ShouldBeTrue(string.Join(" | ", result.Messages.Select(message => message.Message)));
}
