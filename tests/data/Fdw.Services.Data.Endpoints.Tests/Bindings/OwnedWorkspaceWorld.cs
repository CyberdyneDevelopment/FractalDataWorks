using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Services.Configuration;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Fdw.Services.Organizations.Configuration;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>
/// One workspace that owns one container of a shared store, and the routes that change it (FDW-8121). The endpoints, the gate, the ownership
/// decision, the workspace access policy and the authorization service are the real ones; the stores, the workspaces, the writes, the settings
/// and the audit are stand-ins that state their answers and note what was changed and recorded.
/// </summary>
public sealed class OwnedWorkspaceWorld
{
    private const string WorkspaceName = "VendorTeam";
    private const string StoreName = "SharedFeeds";
    private const string PathName = "vendor";
    private const string FeedName = "AcmeFeed";
    private static readonly Guid TenantId = Guid.Parse("0193f100-0000-7000-8000-0000000000aa");
    private static readonly Guid StoreId = Guid.Parse("0193f100-0000-7000-8000-000000000001");
    private static readonly Guid PathId = Guid.Parse("0193f100-0000-7000-8000-000000000010");
    private static readonly Guid FeedId = Guid.Parse("0193f100-0000-7000-8000-000000000020");
    private static readonly Guid WorkspaceId = Guid.Parse("0193f100-0000-7000-8000-0000000000f1");
    private static readonly Guid OrganizationId = Guid.Parse("0193f100-0000-7000-8000-0000000000c1");
    private static readonly Guid AttachmentId = Guid.Parse("0193f100-0000-7000-8000-0000000000a1");
    private static readonly Guid OwnerId = Guid.Parse("0193f100-0000-7000-8000-0000000000d0");
    private static readonly Guid RoleId = Guid.Parse("0193f100-0000-7000-8000-0000000000d5");
    private static readonly Guid CallerId = Guid.Parse("0193f100-0000-7000-8000-0000000000d1");
    private static readonly Guid OtherUserId = Guid.Parse("0193f100-0000-7000-8000-0000000000d2");
    private static readonly Guid ConsumerRowId = Guid.Parse("0193f100-0000-7000-8000-0000000000e1");
    /// <summary>The id of the pending request.</summary>
    public static readonly Guid RequestId = Guid.Parse("0193f100-0000-7000-8000-0000000000e2");

    private readonly List<string> _inUnit = [];

    /// <summary>Gets or sets the value the setting states; null when no setting states one.</summary>
    public string? Setting { get; set; }

    /// <summary>Gets or sets a value indicating whether the settings cannot be read.</summary>
    public bool SettingUnreadable { get; set; }

    /// <summary>Gets or sets the type of the item the workspace owns.</summary>
    public string OwnedType { get; set; } = DataContainerItemType.KindName;

    /// <summary>Gets or sets a value indicating whether the write that makes the change fails.</summary>
    public bool WriteFails { get; set; }

    /// <summary>Gets or sets a value indicating whether the workspace owns the store's path and not the container (FDW-8482).</summary>
    public bool OwnsThePath { get; set; }

    /// <summary>Gets or sets the path a run states it writes in (FDW-8482): the stored path's name unless a scenario states it in other letters.</summary>
    public string StatedPath { get; set; } = PathName;

    /// <summary>Gets or sets a value indicating whether no workspace owns anything of the store (FDW-8482).</summary>
    public bool OwnedByNobody { get; set; }

    /// <summary>Gets or sets a value indicating whether the administrative audit cannot keep a record.</summary>
    public bool RecordFails { get; set; }

    /// <summary>Gets or sets a value indicating whether the users cannot be read by their ids.</summary>
    public bool UsersUnreadable { get; set; }

    /// <summary>Gets or sets how the workspace takes requests to join.</summary>
    public string JoinPolicy { get; set; } = "Closed";

    /// <summary>Gets the ids each read of several users asked for.</summary>
    public List<IReadOnlyCollection<Guid>> UserReads { get; } = [];

    /// <summary>Gets what the admission of the last run answered; null until a run was started.</summary>
    public Result? RunAnswer { get; private set; }

    /// <summary>Gets what was changed.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Gets what was recorded in the administrative audit.</summary>
    public List<AdministrativeChangeEntry> Recorded { get; } = [];

    /// <summary>Gets the workspace a create saved; null until one was saved.</summary>
    public IWorkspaceImplementationConfiguration? Created { get; private set; }

    /// <summary>Returns the routes as a caller reaches them.</summary>
    /// <param name="who">The caller.</param>
    /// <param name="asked">Sets what else the request holds; null for nothing.</param>
    public OwnedWorkspaceRoutes RoutesAs(OwnedWorkspaceCaller who, Action<DefaultHttpContext>? asked = null) => Compose(who, asked);

    private static async IAsyncEnumerable<T> Yield<T>(IEnumerable<T> items)
    {
        foreach (var item in items) yield return item;
        await Task.CompletedTask;
    }

    /// <summary>Gets what the route a scenario asked for its answer answered; null until one was asked.</summary>
    public OwnedWorkspaceAnswer? Answered { get; private set; }

    /// <summary>Gets what the read of a caller's rights answered about the container; null until it was read.</summary>
    public DataStoreItemStanding? Standing { get; private set; }

    /// <summary>Asks a route to make one change as a caller, and keeps the status and the code it answers.</summary>
    public async Task Answer(OwnedWorkspaceCaller caller, string change)
    {
        using var body = new MemoryStream();
        DefaultHttpContext? asked = null;
        var services = Compose(caller, http =>
        {
            http.Response.Body = body;
            asked = http;
        });
        var ct = TestContext.Current.CancellationToken;
        var routes = new Dictionary<string, Func<Task>>(StringComparer.Ordinal)
        {
            ["detaches the container"] = () => services.Detaching().HandleAsync(
                new DetachWorkspaceResourceRequest { Name = WorkspaceName, ResourceAttachmentId = AttachmentId }, ct),
            ["adds a member"] = () => services.Adding().HandleAsync(Member("Contributor"), ct),
            ["raises a member's role"] = () => services.Raising().HandleAsync(
                new UpdateWorkspaceMemberRoleRequest { Name = WorkspaceName, MemberId = ConsumerRowId, MemberRole = "Contributor" }, ct),
            ["approves a request to join"] = () => services.Approving().HandleAsync(
                new ApproveWorkspaceMembershipRequestRequest { Name = WorkspaceName, RequestId = RequestId, GrantedRole = "Contributor" }, ct),
            ["gives the path to the workspace"] = () => services.Assigning().HandleAsync(
                new AssignDataStoreItemOwnerRequest { Name = StoreName, PathName = PathName, Workspace = WorkspaceName }, ct),
        };
        await routes[change]();

        using var sent = JsonDocument.Parse(body.ToArray());
        Answered = new OwnedWorkspaceAnswer(asked!.Response.StatusCode, sent.RootElement.GetProperty("code").GetString()!);
    }

    /// <summary>Reads what a caller may do with the owned container.</summary>
    public async Task ReadRights(OwnedWorkspaceCaller caller)
    {
        var read = await Compose(caller).Ownership.Standings(
            [new DataStoreItemReference(StoreId, PathId, FeedId, new DataStoreItemAddress(StoreName, PathName, FeedName))],
            TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        Standing = readValue!.ShouldHaveSingleItem();
    }

    /// <summary>Makes one change as a caller.</summary>
    public Task Make(OwnedWorkspaceCaller caller, string change)
    {
        var services = Compose(caller);
        var ct = TestContext.Current.CancellationToken;
        var routes = new Dictionary<string, Func<Task>>(StringComparer.Ordinal)
        {
            ["detaches the container"] = () => services.Detaching().HandleAsync(
                new DetachWorkspaceResourceRequest { Name = WorkspaceName, ResourceAttachmentId = AttachmentId }, ct),
            ["closes the workspace"] = () => services.Updating().Change(new UpdateWorkspaceRequest { Name = WorkspaceName, Status = "Archived" }, ct),
            ["deletes the workspace"] = () => services.Deleting().Remove(new WorkspaceNameRequest { Name = WorkspaceName }, ct),
            ["adds a member"] = () => services.Adding().Add(Member("Contributor"), ct),
            ["adds a viewer"] = () => services.Adding().Add(Member("Observer"), ct),
            ["raises a member's role"] = () => services.Raising().Raise(
                new UpdateWorkspaceMemberRoleRequest { Name = WorkspaceName, MemberId = ConsumerRowId, MemberRole = "Contributor" }, ct),
            ["approves a request to join"] = () => services.Approving().HandleAsync(
                new ApproveWorkspaceMembershipRequestRequest { Name = WorkspaceName, RequestId = RequestId, GrantedRole = "Contributor" }, ct),
            ["opens joining without an approval"] = () => services.Updating().Change(
                new UpdateWorkspaceRequest { Name = WorkspaceName, JoinPolicy = "AutoApprove", AutoApproveRole = "Contributor" }, ct),
        };
        return routes[change]();
    }

    private static AddWorkspaceMemberRequest Member(string role) =>
        new() { Name = WorkspaceName, SubjectType = "User", SubjectId = Guid.Parse("0193f100-0000-7000-8000-0000000000d3"), MemberRole = role };

    private WorkspaceResourceConfiguration Owns() => new()
    {
        Id = AttachmentId, Name = FeedName, ResourceType = OwnedType, ResourceId = FeedId, Relationship = "Owns",
    };

    private static WorkspaceMemberConfiguration Row(Guid id, Guid user, string role) => new()
    {
        Id = id, Name = $"User:{user}", SubjectType = "User", SubjectId = user, MemberRole = role, State = "Active",
    };

    // A fresh copy at each read, as a read of the workspace gives: what a route changes in memory is not what the next read answers.
    private WorkspaceConfiguration Workspace(bool callerIsMember)
    {
        List<WorkspaceMemberConfiguration> members =
        [
            Row(ConsumerRowId, OtherUserId, "Consumer"),
            new() { Id = RoleId, Name = $"Role:{RoleId}", SubjectType = "Role", SubjectId = RoleId, MemberRole = "Consumer", State = "Active" },
        ];
        if (callerIsMember) members.Add(Row(Guid.CreateVersion7(), CallerId, "Steward"));
        return new WorkspaceConfiguration
        {
            Id = WorkspaceId, Name = WorkspaceName, Domain = "Workspace", Implementation = WorkspaceConfigurationProvider.ImplementationName, OwnerUserId = OwnerId,
            TenantId = TenantId, OrganizationId = OrganizationId, Status = "Active", Visibility = "Private", JoinPolicy = JoinPolicy,
            Members = members, Resources = [Owns()],
            MembershipRequests =
            [
                new WorkspaceMembershipRequestConfiguration
                {
                    Id = RequestId, Name = "request", SubjectType = "User", SubjectId = Guid.Parse("0193f100-0000-7000-8000-0000000000d4"),
                    RequestedByUserId = OtherUserId, RequestedRole = "Contributor", Status = "Pending",
                },
                new WorkspaceMembershipRequestConfiguration
                {
                    Id = Guid.Parse("0193f100-0000-7000-8000-0000000000e3"), Name = "request of a role", SubjectType = "Role", SubjectId = RoleId,
                    RequestedByUserId = OtherUserId, RequestedRole = "Consumer", Status = "Declined", ReviewedByUserId = OwnerId,
                },
                new WorkspaceMembershipRequestConfiguration
                {
                    Id = Guid.Parse("0193f100-0000-7000-8000-0000000000e4"), Name = "request of a user", SubjectType = "User", SubjectId = OtherUserId,
                    RequestedByUserId = OtherUserId, RequestedRole = "Consumer", Status = "Approved", ReviewedByUserId = CallerId,
                },
            ],
        }.WithDataContents();
    }

    private OwnedWorkspaceRoutes Compose(OwnedWorkspaceCaller who, Action<DefaultHttpContext>? asked = null)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current, Caller(who));

        var workspaces = Workspaces(who.IsMember);
        var stores = Stores();
        var roles = Roles();
        var policy = new WorkspaceAccessPolicy(accessor.Object, roles, new Mock<IDataSetConfigurationProvider>().Object);
        var organizations = Organizations();
        var audit = Audit();
        var ownership = new DataStoreItemOwnership(
            stores, workspaces.Object, policy, Owners(), new DefaultAuthorizationService(null), accessor.Object, organizations, audit,
            Settings(), NullLogger<DataStoreItemOwnership>.Instance);
        var gate = new DataStoreOwnedItemGate(
            stores, ownership, new DataStoreRecordedWriteAudit(audit, NullLogger<DataStoreRecordedWriteAudit>.Instance), accessor.Object, NullLogger<DataStoreOwnedItemGate>.Instance);

        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(It.IsAny<Guid>(), ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IUserImplementationConfiguration>.Succeeded(new Mock<IUserImplementationConfiguration>().Object));
        // The caller has no account here, as a member whose account is gone.
        users.Setup(u => u.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) =>
            {
                UserReads.Add(ids);
                return UsersUnreadable
                    ? Failure.From(DataStoreItemOwnershipLog<OwnedWorkspaceWorld>.StoreNotFound(NullLogger<OwnedWorkspaceWorld>.Instance, "users"))
                    : Result<IReadOnlyList<UserDomainConfiguration>>.Succeeded(
                        [.. new[] { new UserDomainConfiguration { Id = OwnerId, Name = "owner" }, new UserDomainConfiguration { Id = OtherUserId, Name = "consumer" } }
                            .Where(user => ids.Contains(user.Id))]);
            });
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        var permissions = new Mock<IWorkspacePermissions>();
        permissions.Setup(p => p.Remove(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        permissions.Setup(p => p.Create(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

        Action<DefaultHttpContext> context = http =>
        {
            http.AddTestServices(services => services
                .AddLogging()
                .AddSingleton<IWorkspaceOwnedItemGate>(gate)
                .AddSingleton(Retirement())
                .AddSingleton(Releases())
                .AddSingleton(organizations)
                .AddSingleton(users.Object)
                .AddSingleton(gateways.Object)
                .AddSingleton(Variations())
                .AddSingleton(NeverPromoted())
                .AddSingleton(roles)
                .AddSingleton(permissions.Object)
                .AddSingleton<IWorkspaceAccessPolicy>(policy)
                .AddSingleton<IWorkspaceTemplates>(new WorkspaceTemplates(
                    WorkspaceTemplateDoubles.Reading(
                        WorkspaceTemplateDoubles.Template("Data", isDefault: true),
                        WorkspaceTemplateDoubles.Template("Records", itemTypes: "Document"),
                        WorkspaceTemplateDoubles.Template("Platform", isOffered: false)),
                    WorkspaceTemplateDoubles.Limit(null)))
                .AddSingleton<IWorkspaceWriter>(new WorkspaceWriter(workspaces.Object, [new PermissionsOfWorkspace(permissions.Object)])));
            asked?.Invoke(http);
        };
        return new OwnedWorkspaceRoutes(context, workspaces.Object, policy, accessor.Object, ownership);
    }

    private Mock<IWorkspaceConfigurationProvider> Workspaces(bool callerIsMember)
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        workspaces.Setup(w => w.Get(WorkspaceName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IWorkspaceImplementationConfiguration>.Succeeded(Workspace(callerIsMember)));
        workspaces.Setup(w => w.Get(WorkspaceName, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IWorkspaceImplementationConfiguration>.Succeeded(Workspace(callerIsMember)));
        workspaces.Setup(w => w.Get(WorkspaceId, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IWorkspaceImplementationConfiguration>.Succeeded(Workspace(callerIsMember)));
        workspaces.Setup(w => w.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded([Workspace(callerIsMember)]));
        workspaces.Setup(w => w.Update(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Write("save"));
        workspaces.Setup(w => w.Delete(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(() => Write("delete"));
        workspaces.Setup(w => w.Get(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<ConfigurationPage<IWorkspaceImplementationConfiguration>>.Succeeded(
                new ConfigurationPage<IWorkspaceImplementationConfiguration>(0, 50, false, _ => Yield<IWorkspaceImplementationConfiguration>([Workspace(callerIsMember)]))));
        // The create route calls Create, never Save (FDW-9487): Save is an upsert by name. The change is recorded as the workspace's own write, "save".
        workspaces.Setup(w => w.Create(
                It.IsAny<IWorkspaceImplementationConfiguration>(), "Workspace", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IWorkspaceImplementationConfiguration saved, string _, string _, string _, CancellationToken _) =>
            {
                Created = saved;
                return Write("save");
            });
        workspaces.Setup(w => w.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                // The owning tenant is the one the database stamps from the session, so a read after the save carries it.
                Created!.TenantId = TenantId;
                return Created is { } created ? Result<IWorkspaceImplementationConfiguration>.Succeeded(created) : Result<IWorkspaceImplementationConfiguration>.NoValue();
            });
        workspaces.Setup(w => w.UpdateAlongside(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<Func<ConfigurationWriteScope, CancellationToken, Task<Result>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (IWorkspaceImplementationConfiguration _, string _, string _, string _,
                Func<ConfigurationWriteScope, CancellationToken, Task<Result>> alongside, CancellationToken token) =>
            {
                // One unit: what is written inside it is made only if every write of it, the workspace's own included, succeeds.
                _inUnit.Clear();
                var within = await alongside(null!, token);
                return within.IsFailure ? within : Write([.. _inUnit, "save"]);
            });
        return workspaces;
    }

    // One write: made whole, or failed with nothing changed.
    private Result Write(params string[] changes)
    {
        if (WriteFails) return Failure.From(DataStoreItemOwnershipLog<OwnedWorkspaceWorld>.StoreNotFound(NullLogger<OwnedWorkspaceWorld>.Instance, "write"));

        Changes.AddRange(changes);
        return Result.Succeeded();
    }

    /// <summary>Admits a pipeline run, as a caller, that writes one container of the shared store (FDW-8482).</summary>
    public async Task Run(OwnedWorkspaceCaller who, string container)
    {
        // No ambient caller before the admission: the run's identity has to be what the decision reads.
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current, null);
        var stores = Stores();
        var audit = Audit();
        var roles = Roles();
        var ownership = new DataStoreItemOwnership(
            stores, Workspaces(who.IsMember).Object, new WorkspaceAccessPolicy(accessor.Object, roles, new Mock<IDataSetConfigurationProvider>().Object),
            Owners(), new DefaultAuthorizationService(null), accessor.Object, Organizations(), audit, Settings(), NullLogger<DataStoreItemOwnership>.Instance);
        var writes = new DataStoreRunWrites(
            stores, ownership, new DataStoreRecordedWriteAudit(audit, NullLogger<DataStoreRecordedWriteAudit>.Instance), accessor.Object, NullLogger<DataStoreRunWrites>.Instance);

        RunAnswer = await writes.Admit(
            Caller(who), "Landing", [new DataStoreRunTarget(StoreName, StatedPath, container)], TestContext.Current.CancellationToken);
    }

    private static IAuthenticationContext Caller(OwnedWorkspaceCaller who)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.UserId).Returns(CallerId.ToString());
        caller.SetupGet(c => c.IsAuthenticated).Returns(who.SignedIn);
        caller.SetupGet(c => c.ActiveTenantId).Returns(TenantId);
        caller.SetupGet(c => c.Roles).Returns([]);
        caller.SetupGet(c => c.Permissions).Returns(who.Permissions);
        caller.SetupGet(c => c.Claims).Returns(who.GlobalTenant
            ? new Dictionary<string, object>(StringComparer.Ordinal) { ["globalTenant"] = "true" }
            : new Dictionary<string, object>(StringComparer.Ordinal));
        return caller.Object;
    }

    private static IRoleConfigurationProvider Roles()
    {
        var roles = new Mock<IRoleConfigurationProvider>();
        roles.Setup(r => r.Get(It.IsAny<int>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IRoleImplementationConfiguration>>.Succeeded([]));
        roles.Setup(r => r.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<RoleDomainConfiguration>>.Succeeded([new RoleDomainConfiguration { Id = RoleId, Name = "Analysts" }]));
        return roles.Object;
    }

    private static IDataSetVariationConfigurationProvider Variations()
    {
        var variations = new Mock<IDataSetVariationConfigurationProvider>();
        variations.Setup(v => v.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<ConfigurationPage<DataSetVariationDomainConfiguration>>.Succeeded(
                new ConfigurationPage<DataSetVariationDomainConfiguration>(0, 50, false, _ => Yield<DataSetVariationDomainConfiguration>([]))));
        return variations.Object;
    }

    private static IPromotionSources NeverPromoted()
    {
        var sources = new Mock<IPromotionSources>();
        sources.Setup(s => s.PromotedFromIn(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>.Succeeded(
                new Dictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>()));
        return sources.Object;
    }

    private static IDataStoreConfigurationProvider Stores()
    {
        IDataStoreImplementationConfiguration store = new DataStoreImplementationConfiguration
        {
            Id = StoreId, Name = StoreName, Domain = "DataStore", Implementation = "MsSql",
            Paths = [new DataPathConfiguration { Id = PathId, Name = PathName, PathValue = PathName, Containers = [new DataContainerConfiguration { Id = FeedId, Name = FeedName }] }],
        };
        var stores = new Mock<IDataStoreConfigurationProvider>();
        stores.Setup(s => s.Get(It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([store]));
        stores.Setup(s => s.Get(StoreName, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store));
        stores.Setup(s => s.Get(StoreName, It.IsAny<int>(), It.IsAny<ChildNarrowing>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store));
        stores.Setup(s => s.TenantOf(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(TenantId));
        stores.Setup(s => s.TenantsOf(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyDictionary<Guid, Guid>>.Succeeded(new Dictionary<Guid, Guid> { [StoreId] = TenantId }));
        stores.Setup(s => s.PermitWrite(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        stores.Setup(s => s.PermitWriteOf(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        return stores.Object;
    }

    private IWorkspaceResourceOwners Owners()
    {
        var owners = new Mock<IWorkspaceResourceOwners>();
        owners.Setup(o => o.Owned(DataPathItemType.KindName, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => OwnedRows(OwnsThePath, PathId));
        owners.Setup(o => o.Owned(DataContainerItemType.KindName, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => OwnedRows(!OwnsThePath, FeedId));
        return owners.Object;
    }

    private Result<IReadOnlyList<WorkspaceResourceOwner>> OwnedRows(bool owned, Guid item) =>
        Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded(owned && !OwnedByNobody ? [new WorkspaceResourceOwner(AttachmentId, item, WorkspaceId)] : []);

    // What a close releases with, in the unit of the workspace's write. A delete takes the rows with it, in its own write.
    private IWorkspaceResourceOwners Releases()
    {
        var owners = new Mock<IWorkspaceResourceOwners>();
        owners.Setup(o => o.ReleaseOnArchive(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback(() => _inUnit.Add("release"))
            .ReturnsAsync(Result<IReadOnlyList<WorkspaceResourceConfiguration>>.Succeeded([]));
        return owners.Object;
    }

    private IWorkspaceChildRetirement Retirement()
    {
        var retirement = new Mock<IWorkspaceChildRetirement>();
        retirement.Setup(r => r.DetachResource(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<WorkspaceResourceConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Write("detach"));
        return retirement.Object;
    }

    private static IOrganizationConfigurationProvider Organizations()
    {
        var organization = new OrganizationImplementationConfiguration { Id = OrganizationId, Name = "Acme" };
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations.Setup(o => o.Get(OrganizationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IOrganizationImplementationConfiguration>.Succeeded(organization));
        organizations.Setup(o => o.GetDefault(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IOrganizationImplementationConfiguration>.Succeeded(organization));
        organizations.Setup(o => o.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IOrganizationImplementationConfiguration>>.Succeeded([organization]));
        return organizations.Object;
    }

    private IAdministrativeAudit Audit()
    {
        var audit = new Mock<IAdministrativeAudit>();
        audit.Setup(a => a.RecordAll(It.IsAny<IReadOnlyList<AdministrativeChangeEntry>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<AdministrativeChangeEntry> entries, CancellationToken _) =>
            {
                if (RecordFails) return Failure.From(DataStoreItemOwnershipLog<OwnedWorkspaceWorld>.StoreNotFound(NullLogger<OwnedWorkspaceWorld>.Instance, "audit"));

                Recorded.AddRange(entries);
                return Result.Succeeded();
            });
        return audit.Object;
    }

    private IInheritedSettings Settings()
    {
        var settings = new Mock<IInheritedSettings>();
        settings.Setup(s => s.InForce(It.IsAny<SettingScope>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => SettingUnreadable
                ? Failure.From(DataStoreItemOwnershipLog<OwnedWorkspaceWorld>.StoreNotFound(NullLogger<OwnedWorkspaceWorld>.Instance, "settings"))
                : Result<IReadOnlyList<EffectiveSetting>>.Succeeded(Setting is null
                    ? []
                    : [new EffectiveSetting(SettingDefinitions.DataStoreOwnerNonMemberWrite, "String", null, Setting, SettingScope.TenantLevel, null)]));
        return settings.Object;
    }
}
