using System;
using System.Collections.Generic;
using System.Linq;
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
using Fdw.Services.Data.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>
/// One workspace that owns one container of a shared store, and the routes that change it (FDW-8121). The endpoints, the gate, the ownership
/// decision, the workspace access policy and the authorization service are the real ones; the stores, the workspaces, the writes, the settings
/// and the audit are stand-ins that state their answers and note what was changed and recorded.
/// </summary>
public sealed class OwnedWorkspaceWorld
{
    private const string WorkspaceName = "VendorTeam";
    private static readonly Guid TenantId = Guid.Parse("0193f100-0000-7000-8000-0000000000aa");
    private static readonly Guid StoreId = Guid.Parse("0193f100-0000-7000-8000-000000000001");
    private static readonly Guid PathId = Guid.Parse("0193f100-0000-7000-8000-000000000010");
    private static readonly Guid FeedId = Guid.Parse("0193f100-0000-7000-8000-000000000020");
    private static readonly Guid WorkspaceId = Guid.Parse("0193f100-0000-7000-8000-0000000000f1");
    private static readonly Guid OrganizationId = Guid.Parse("0193f100-0000-7000-8000-0000000000c1");
    private static readonly Guid AttachmentId = Guid.Parse("0193f100-0000-7000-8000-0000000000a1");
    private static readonly Guid CallerId = Guid.Parse("0193f100-0000-7000-8000-0000000000d1");
    private static readonly Guid OtherUserId = Guid.Parse("0193f100-0000-7000-8000-0000000000d2");
    private static readonly Guid ConsumerRowId = Guid.Parse("0193f100-0000-7000-8000-0000000000e1");
    private static readonly Guid RequestId = Guid.Parse("0193f100-0000-7000-8000-0000000000e2");

    private readonly List<string> _inUnit = [];

    /// <summary>Gets or sets the value the setting states; null when no setting states one.</summary>
    public string? Setting { get; set; }

    /// <summary>Gets or sets a value indicating whether the settings cannot be read.</summary>
    public bool SettingUnreadable { get; set; }

    /// <summary>Gets or sets a value indicating whether the write that makes the change fails.</summary>
    public bool WriteFails { get; set; }

    /// <summary>Gets what was changed.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Gets what was recorded in the administrative audit.</summary>
    public List<AdministrativeChangeEntry> Recorded { get; } = [];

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

    private static WorkspaceResourceConfiguration Owns() => new()
    {
        Id = AttachmentId, Name = "AcmeFeed", ResourceType = DataContainerResourceKind.KindName, ResourceId = FeedId, Relationship = "Owns",
    };

    private static WorkspaceMemberConfiguration Row(Guid id, Guid user, string role) => new()
    {
        Id = id, Name = $"User:{user}", SubjectType = "User", SubjectId = user, MemberRole = role, State = "Active",
    };

    // A fresh copy at each read, as a read of the workspace gives: what a route changes in memory is not what the next read answers.
    private static WorkspaceImplementationConfiguration Workspace(bool callerIsMember)
    {
        List<WorkspaceMemberConfiguration> members = [Row(ConsumerRowId, OtherUserId, "Consumer")];
        if (callerIsMember) members.Add(Row(Guid.CreateVersion7(), CallerId, "Steward"));
        return new WorkspaceImplementationConfiguration
        {
            Id = WorkspaceId, Name = WorkspaceName, Domain = "Workspace", Implementation = "Workspace", OwnerUserId = Guid.CreateVersion7(),
            TenantId = TenantId, OrganizationId = OrganizationId, Status = "Active", Visibility = "Private", JoinPolicy = "Closed",
            Members = members, Resources = [Owns()],
            MembershipRequests =
            [
                new WorkspaceMembershipRequestConfiguration
                {
                    Id = RequestId, Name = "request", SubjectType = "User", SubjectId = Guid.Parse("0193f100-0000-7000-8000-0000000000d4"),
                    RequestedByUserId = OtherUserId, RequestedRole = "Contributor", Status = "Pending",
                },
            ],
        };
    }

    private OwnedWorkspaceRoutes Compose(OwnedWorkspaceCaller who)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.UserId).Returns(CallerId.ToString());
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.Roles).Returns([]);
        caller.SetupGet(c => c.Permissions).Returns(who.Permissions);
        caller.SetupGet(c => c.Claims).Returns(who.GlobalTenant
            ? new Dictionary<string, object>(StringComparer.Ordinal) { ["globalTenant"] = "true" }
            : new Dictionary<string, object>(StringComparer.Ordinal));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current, caller.Object);

        var workspaces = Workspaces(who.IsMember);
        var stores = Stores();
        var roles = new Mock<IRoleConfigurationProvider>();
        roles.Setup(r => r.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IRoleImplementationConfiguration>>.Success([]));
        var policy = new WorkspaceAccessPolicy(accessor.Object, roles.Object, new Mock<IDataSetConfigurationProvider>().Object);
        var organizations = Organizations();
        var audit = Audit();
        var ownership = new DataStoreItemOwnership(
            stores, workspaces.Object, policy, Owners(), new DefaultAuthorizationService(null), accessor.Object, organizations, audit,
            Settings(), NullLogger<DataStoreItemOwnership>.Instance);
        var gate = new DataStoreOwnedItemGate(
            stores, ownership, new DataStoreRecordedWriteAudit(audit, NullLogger.Instance), accessor.Object, NullLogger.Instance);

        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(It.IsAny<Guid>(), ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IUserImplementationConfiguration>.Success(new Mock<IUserImplementationConfiguration>().Object));
        var permissions = new Mock<IWorkspacePermissions>();
        permissions.Setup(p => p.Remove(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        Action<DefaultHttpContext> context = http => http.AddTestServices(services => services
            .AddLogging()
            .AddSingleton<IWorkspaceOwnedItemGate>(gate)
            .AddSingleton(Retirement())
            .AddSingleton(Releases())
            .AddSingleton(organizations)
            .AddSingleton(users.Object)
            .AddSingleton(roles.Object)
            .AddSingleton(permissions.Object));
        return new OwnedWorkspaceRoutes(context, workspaces.Object, policy, accessor.Object);
    }

    private Mock<IWorkspaceConfigurationProvider> Workspaces(bool callerIsMember)
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        workspaces.Setup(w => w.Get(WorkspaceName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IWorkspaceImplementationConfiguration>.Success(Workspace(callerIsMember)));
        workspaces.Setup(w => w.Get(WorkspaceId, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IWorkspaceImplementationConfiguration>.Success(Workspace(callerIsMember)));
        workspaces.Setup(w => w.GetSet(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Success([Workspace(callerIsMember)]));
        workspaces.Setup(w => w.Update(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Write("save"));
        workspaces.Setup(w => w.Delete(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(() => Write("delete"));
        workspaces.Setup(w => w.UpdateAlongside(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<Func<ConfigurationWriteScope, CancellationToken, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (IWorkspaceImplementationConfiguration _, string _, string _, string _,
                Func<ConfigurationWriteScope, CancellationToken, Task<IGenericResult>> alongside, CancellationToken token) =>
            {
                // One unit: what is written inside it is made only if every write of it, the workspace's own included, succeeds.
                _inUnit.Clear();
                var within = await alongside(null!, token);
                return within.IsFailure ? within : Write([.. _inUnit, "save"]);
            });
        return workspaces;
    }

    // One write: made whole, or failed with nothing changed.
    private IGenericResult Write(params string[] changes)
    {
        if (WriteFails) return GenericResult.Failure(DataStoreItemOwnershipLog.StoreNotFound(NullLogger.Instance, "write"));

        Changes.AddRange(changes);
        return GenericResult.Success();
    }

    private static IDataStoreConfigurationProvider Stores()
    {
        IDataStoreImplementationConfiguration store = new DataStoreImplementationConfiguration
        {
            Id = StoreId, Name = "SharedFeeds", Domain = "DataStore", Implementation = "MsSql",
            Paths = [new DataPathConfiguration { Id = PathId, Name = "vendor", Containers = [new DataContainerConfiguration { Id = FeedId, Name = "AcmeFeed" }] }],
        };
        var stores = new Mock<IDataStoreConfigurationProvider>();
        stores.Setup(s => s.Get(It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Success([store]));
        stores.Setup(s => s.TenantOf(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<Guid>.Success(TenantId));
        stores.Setup(s => s.PermitWrite(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        stores.Setup(s => s.PermitWriteOf(TenantId)).Returns(GenericResult.Success());
        return stores.Object;
    }

    private static IWorkspaceResourceOwners Owners()
    {
        var owners = new Mock<IWorkspaceResourceOwners>();
        owners.Setup(o => o.Owned(DataPathResourceKind.KindName, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<WorkspaceResourceOwner>>.Success([]));
        owners.Setup(o => o.Owned(DataContainerResourceKind.KindName, TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<WorkspaceResourceOwner>>.Success([new WorkspaceResourceOwner(AttachmentId, FeedId, WorkspaceId)]));
        return owners.Object;
    }

    // What a close releases with, in the unit of the workspace's write. A delete takes the rows with it, in its own write.
    private IWorkspaceResourceOwners Releases()
    {
        var owners = new Mock<IWorkspaceResourceOwners>();
        owners.Setup(o => o.ReleaseOnArchive(
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback(() => _inUnit.Add("release"))
            .ReturnsAsync(GenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>.Success([]));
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

    private static IOrganizationProvider Organizations()
    {
        var organization = new OrganizationConfiguration { Id = OrganizationId, Name = "Acme" };
        var organizations = new Mock<IOrganizationProvider>();
        organizations.Setup(o => o.Get(OrganizationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<OrganizationConfiguration>.Success(organization));
        organizations.Setup(o => o.GetSet(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<OrganizationConfiguration>>.Success([organization]));
        return organizations.Object;
    }

    private IAdministrativeAudit Audit()
    {
        var audit = new Mock<IAdministrativeAudit>();
        audit.Setup(a => a.RecordAll(It.IsAny<IReadOnlyList<AdministrativeChangeEntry>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<AdministrativeChangeEntry> entries, CancellationToken _) =>
            {
                Recorded.AddRange(entries);
                return GenericResult.Success();
            });
        return audit.Object;
    }

    private IInheritedSettings Settings()
    {
        var settings = new Mock<IInheritedSettings>();
        settings.Setup(s => s.InForce(It.IsAny<SettingScope>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => SettingUnreadable
                ? GenericResult<IReadOnlyList<EffectiveSetting>>.Failure(DataStoreItemOwnershipLog.StoreNotFound(NullLogger.Instance, "settings"))
                : GenericResult<IReadOnlyList<EffectiveSetting>>.Success(Setting is null
                    ? []
                    : [new EffectiveSetting(SettingDefinitions.DataStoreOwnerNonMemberWrite, "String", null, Setting, SettingScope.TenantLevel, null)]));
        return settings.Object;
    }
}
