using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Data.Results;
using Fdw.Messages;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Data.Logging;
using Fdw.Services.Settings;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Records and reads the owner of a path or a container of a shared data store, and decides whose scope a write of one is decided at (FDW-6967).
/// </summary>
/// <remarks>
/// <para>
/// The owner rows are read as the store's tenant, so who owns an item never depends on which workspaces the caller may see; the owning workspaces'
/// names and organizations are read the same way, so the item shows its owner to anyone who may see the item. A decision reads the owning workspace
/// as the caller: a caller who cannot see it cannot write it.
/// </para>
/// <para>
/// There is one decision. A write asks it for one item, answering each of its questions as it is asked; a read of many items
/// (<see cref="Standings"/>) reads the answers in sets first and asks the same decision once for each scope (FDW-8015).
/// </para>
/// <para>
/// An owned item is decided at its owner's scope (FDW-7990). A member of the owner writes as one and is never recorded. A platform administrator
/// may write past that scope: a caller who is no member of the owner, acts in the global tenant and holds <c>datastores:override-owner</c> is
/// allowed once the store's cross-tenant check agrees, and the write is recorded. Anyone else is answered by the owner's workspace rule
/// (<see cref="IWorkspaceAccessPolicy.MayWrite"/>), and one it admits who is no member is then answered by the setting
/// <c>DataStoreOwnerNonMemberWrite</c> in force for the owner's tenant: recorded, allowed without a record, or refused. An unowned item is
/// decided by the store's rule as before: <c>datastores:write</c>, then the cross-tenant check.
/// </para>
/// </remarks>
public sealed class DataStoreItemOwnership : IDataStoreItemOwnership
{
    private const string StoreResource = "datastores";
    private const string WriteAction = "write";
    private const string OverrideOwnerAction = "override-owner";

    private readonly IDataStoreConfigurationProvider _stores;
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IWorkspaceResourceOwners _owners;
    private readonly IFrameworkAuthorizationService _authorization;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly DataStoreRecordedWriteAudit _recorded;
    private readonly DataStoreNonMemberWriteSetting _nonMembers;
    private readonly ILogger<DataStoreItemOwnership> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreItemOwnership"/> class.</summary>
    /// <param name="stores">Reads the store, its tenant, and asks the store's cross-tenant check.</param>
    /// <param name="workspaces">Reads the owning and the named workspace.</param>
    /// <param name="access">Decides whether the caller may change a workspace: the owner's scope.</param>
    /// <param name="owners">Reads and writes the <c>Owns</c> rows.</param>
    /// <param name="authorization">Answers whether the caller holds the store's write permission, or the owner override.</param>
    /// <param name="accessor">The caller's authentication context.</param>
    /// <param name="organizations">Reads the organizations of the owning workspaces.</param>
    /// <param name="audit">The administrative audit, where writes by non-members of an owner are recorded.</param>
    /// <param name="settings">Reads the setting for writes by non-members of an owner.</param>
    /// <param name="logger">The logger.</param>
    public DataStoreItemOwnership(
        IDataStoreConfigurationProvider stores,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IWorkspaceResourceOwners owners,
        IFrameworkAuthorizationService authorization,
        IAuthenticationContextAccessor accessor,
        IOrganizationConfigurationProvider organizations,
        IAdministrativeAudit audit,
        IInheritedSettings settings,
        ILogger<DataStoreItemOwnership>? logger = null)
    {
        _stores = stores;
        _workspaces = workspaces;
        _access = access;
        _owners = owners;
        _authorization = authorization;
        _accessor = accessor;
        _organizations = organizations;
        _logger = logger ?? NullLogger<DataStoreItemOwnership>.Instance;
        _recorded = new DataStoreRecordedWriteAudit(audit, _logger);
        _nonMembers = new DataStoreNonMemberWriteSetting(settings, _logger);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<DataStoreItemOwners>> Owners(Guid storeId, CancellationToken cancellationToken = default)
    {
        var tenant = await _stores.TenantOf(storeId, cancellationToken).ConfigureAwait(false);
        if (tenant.IsFailure) return tenant.ToNewResult<DataStoreItemOwners>();

        return await OwnersIn(tenant.Value, null, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<DataStoreWritePermit>> MayWrite(
        Guid storeId, DataStoreItemAddress item, DataStoreItemOwner? owner, CancellationToken cancellationToken = default)
    {
        if (_accessor.Current is not { IsAuthenticated: true } caller)
            return GenericResult<DataStoreWritePermit>.Failure(DataStoreItemOwnershipLog.CallerUnresolved(_logger, item.ToString()));

        return await Decide(caller, item, owner, AsAsked(caller, storeId, item), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<DataStoreWritePermit>> MayWriteAsRun(
        Guid storeId, DataStoreItemAddress item, DataStoreItemOwner? owner, CancellationToken cancellationToken = default)
    {
        if (_accessor.Current is not { IsAuthenticated: true } caller)
            return GenericResult<DataStoreWritePermit>.Failure(DataStoreItemOwnershipLog.CallerUnresolved(_logger, item.ToString()));

        // The one place a run differs from a change of the item (FDW-8482): the owning workspace's own rule, which asks the permission workspaces:write
        // of a non-member, is not asked, so the setting for writes by non-members decides alone. To ask it of a run too, answer it as MayWrite does.
        var facts = AsAsked(caller, storeId, item) with { ByOwnersRule = (_, _) => Task.FromResult(GenericResult.Success()) };
        return await Decide(caller, item, owner, facts, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<DataStoreStandingPermit>> MayGiveStanding(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        if (_accessor.Current is not { IsAuthenticated: true } caller)
            return GenericResult<DataStoreStandingPermit>.Failure(DataStoreItemOwnershipLog.CallerUnresolved(_logger, workspace.Name));

        if (workspace.TenantId is not { } tenantId)
            return GenericResult<DataStoreStandingPermit>.Failure(DataStoreItemOwnershipLog.ReleasingWorkspaceWithoutTenant(_logger, workspace.Name));

        // The workspace's own rule for the change was asked by what makes it, before this: who may add a member, change a role, approve a request or
        // change how one joins is that rule's. This asks what it does not.
        var verdict = await Verdict(
            new DataStoreOwnerFacts(
                token => _access.StandsAsMember(workspace, DataStoreItemType.KindName, token),
                token => HoldsOverride(caller, token),
                token => _stores.PermitWriteOf(tenantId, token),
                _ => Task.FromResult(GenericResult.Success()),
                token => _nonMembers.For(tenantId, token)),
            cancellationToken).ConfigureAwait(false);
        if (!verdict.IsSuccess || verdict.Value is null) return verdict.ToNewResult<DataStoreStandingPermit>();

        if (verdict.Value.Refused)
        {
            return GenericResult<DataStoreStandingPermit>.Failure(DataStoreItemOwnershipLog.StandingRefused(
                _logger, workspace.Name, SettingDefinitions.DataStoreOwnerNonMemberWrite, verdict.Value.Setting!.Name));
        }

        return GenericResult<DataStoreStandingPermit>.Success(new DataStoreStandingPermit(caller.UserId, verdict.Value.RecordedAs));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<DataStoreItemStanding>>> Standings(
        IReadOnlyList<DataStoreItemReference> items, CancellationToken cancellationToken = default)
    {
        if (items.Count == 0) return GenericResult<IReadOnlyList<DataStoreItemStanding>>.Success([]);

        if (_accessor.Current is not { IsAuthenticated: true } caller)
            return GenericResult<IReadOnlyList<DataStoreItemStanding>>.Failure(DataStoreItemOwnershipLog.CallerUnresolved(_logger, Describe(items)));

        var tenants = await _stores.TenantsOf([.. items.Select(item => item.StoreId).Distinct()], cancellationToken).ConfigureAwait(false);
        if (tenants.IsFailure) return Undecided(items, "the data stores' tenants", tenants, cancellationToken);

        var owners = await OwnersByTenant(items, tenants.Value!, cancellationToken).ConfigureAwait(false);
        if (owners.IsFailure) return Undecided(items, "the owners", owners, cancellationToken);

        var scoped = items.Select(item => new ScopedItem(
            item, tenants.Value![item.StoreId], owners.Value![tenants.Value[item.StoreId]])).ToList();
        var standings = await OwningStandings(scoped, cancellationToken).ConfigureAwait(false);
        if (standings.IsFailure) return Undecided(items, "your standing in the owning workspaces", standings, cancellationToken);

        var permissions = await Permissions(caller, cancellationToken).ConfigureAwait(false);
        if (permissions.IsFailure) return Undecided(items, "your permissions", permissions, cancellationToken);

        return await Answer(caller, scoped, standings.Value!, permissions.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<DataStoreItemOwner>> Assign(DataStoreItemAddress item, string workspaceName, CancellationToken cancellationToken = default)
    {
        var found = await Find(item, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure) return found.ToNewResult<DataStoreItemOwner>();
        var (store, path, container, owners) = found.Value;

        var workspace = await _workspaces.Get(workspaceName, cancellationToken).ConfigureAwait(false);
        if (workspace.IsFailure) return workspace.ToNewResult<DataStoreItemOwner>();
        if (workspace.Value is null)
            return GenericResult<DataStoreItemOwner>.Failure(DataStoreItemOwnershipLog.WorkspaceNotFound(_logger, workspaceName));

        // The same owner again is the state asked for; another owner must release it first, so one item never has two.
        if (owners.OwnOf(path, container) is { } current)
        {
            return current.WorkspaceId == workspace.Value.Id
                ? GenericResult<DataStoreItemOwner>.Success(current)
                : GenericResult<DataStoreItemOwner>.Failure(DataStoreItemOwnershipLog.OwnedByAnother(_logger, item.ToString(), current.WorkspaceName));
        }

        if (workspace.Value.TenantId != owners.TenantId)
            return GenericResult<DataStoreItemOwner>.Failure(DataStoreItemOwnershipLog.WorkspaceNotInStoreTenant(_logger, item.ToString(), workspaceName));

        var permitted = await MayLend(store.Id, item, owners.Of(path, container), workspace.Value, cancellationToken).ConfigureAwait(false);
        if (permitted.IsFailure) return permitted.ToNewResult<DataStoreItemOwner>();

        // Read before the write, so an owner that is recorded is always one that can be shown.
        var organization = await OrganizationName(workspace.Value, owners.TenantId, cancellationToken).ConfigureAwait(false);
        if (organization.IsFailure) return organization.ToNewResult<DataStoreItemOwner>();

        var owned = await Lend(store.Id, item, new DataStoreItemTarget(path, container), workspace.Value, permitted.Value!, cancellationToken).ConfigureAwait(false);
        if (owned.IsFailure) return owned.ToNewResult<DataStoreItemOwner>();

        DataStoreItemOwnershipLog.OwnerAssigned(_logger, item.ToString(), workspace.Value.Name);
        return GenericResult<DataStoreItemOwner>.Success(
            new DataStoreItemOwner(workspace.Value.Id, workspace.Value.Name, workspace.Value.OrganizationId, organization.Value!, owned.Value!.Id, ThroughPath: false));
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Release(DataStoreItemAddress item, CancellationToken cancellationToken = default)
    {
        var found = await Find(item, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure) return found;
        var (store, path, container, owners) = found.Value;

        if (owners.OwnOf(path, container) is not { } owner)
            return GenericResult.Failure(DataStoreItemOwnershipLog.NotOwned(_logger, item.ToString()));

        // Decided at the owner's scope, as every write of the item is: the store's administrators release an owned item only as that scope or the
        // platform administrator's override allows, and a non-member that scope admits only as the setting for non-member writes allows.
        var permitted = await MayWrite(store.Id, item, owner, cancellationToken).ConfigureAwait(false);
        if (permitted.IsFailure) return permitted;

        var target = new DataStoreItemTarget(path, container);
        IReadOnlyList<DataStoreRecordedWrite> records = permitted.Value!.Recorded is { } bypass
            ? [DataStoreRecordedWrite.OfRelease(permitted.Value.UserId, bypass, store.Id, item, target)]
            : [];
        var recorded = await _recorded.Record(records, cancellationToken).ConfigureAwait(false);
        if (recorded.IsFailure) return recorded;

        var released = await _recorded.Settle(records, await _owners.Release(
            new WorkspaceResourceOwner(owner.AttachmentId, container is null ? path.Id : container.Id, owner.WorkspaceId), cancellationToken).ConfigureAwait(false))
            .ConfigureAwait(false);
        if (released.IsFailure) return released;

        DataStoreItemOwnershipLog.OwnerReleased(_logger, item.ToString(), owner.WorkspaceName);
        return GenericResult.Success();
    }

    /// <inheritdoc />
    public async Task<IGenericResult> RecordLend(
        Guid storeId, DataStoreItemAddress item, DataPathConfiguration path, DataContainerConfiguration? container,
        IWorkspaceImplementationConfiguration workspace, DataStoreWritePermit permit, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DataStoreRecordedWrite> records = permit.Recorded is { } bypass
            ? [DataStoreRecordedWrite.OfAssign(permit.UserId, bypass, storeId, item, new DataStoreItemTarget(path, container), workspace)]
            : [];
        return await _recorded.Record(records, cancellationToken).ConfigureAwait(false);
    }

    // The one decision of a write, whoever asks it and however its questions are answered.
    private Task<IGenericResult<DataStoreWritePermit>> Decide(
        IAuthenticationContext caller, DataStoreItemAddress item, DataStoreItemOwner? owner, DataStoreWriteFacts facts, CancellationToken cancellationToken) =>
        owner is null
            ? DecideUnowned(caller, item, facts, cancellationToken)
            : DecideOwned(caller, item, owner, facts, cancellationToken);

    // An item nobody owns is decided by the store's rule: the permission, then the cross-tenant check.
    private async Task<IGenericResult<DataStoreWritePermit>> DecideUnowned(
        IAuthenticationContext caller, DataStoreItemAddress item, DataStoreWriteFacts facts, CancellationToken cancellationToken)
    {
        DataStoreItemOwnershipLog.WriteDecidedAt(_logger, item.ToString(), "its data store");
        var permitted = await facts.HoldsStoreWrite(cancellationToken).ConfigureAwait(false);
        if (permitted.IsFailure) return permitted.ToNewResult<DataStoreWritePermit>();
        if (!permitted.Value)
        {
            return GenericResult<DataStoreWritePermit>.Failure(
                DataStoreItemOwnershipLog.StorePermissionMissing(_logger, item.ToString(), string.Concat(StoreResource, ":", WriteAction)));
        }

        var crossTenant = await facts.CrossTenant(cancellationToken).ConfigureAwait(false);
        return crossTenant.IsFailure ? crossTenant.ToNewResult<DataStoreWritePermit>() : Permitted(caller);
    }

    // An owned item, asked of the one verdict about its owner.
    private async Task<IGenericResult<DataStoreWritePermit>> DecideOwned(
        IAuthenticationContext caller, DataStoreItemAddress item, DataStoreItemOwner owner, DataStoreWriteFacts facts, CancellationToken cancellationToken)
    {
        DataStoreItemOwnershipLog.WriteDecidedAt(_logger, item.ToString(), string.Concat("workspace '", owner.WorkspaceName, "'"));
        var verdict = await Verdict(
            new DataStoreOwnerFacts(
                token => facts.IsMember(owner, token), facts.HoldsOverride, facts.CrossTenant, token => facts.ByOwnersRule(owner, token),
                facts.NonMemberWrite),
            cancellationToken).ConfigureAwait(false);
        if (!verdict.IsSuccess || verdict.Value is null) return verdict.ToNewResult<DataStoreWritePermit>();

        if (verdict.Value.Refused)
        {
            return GenericResult<DataStoreWritePermit>.Failure(DataStoreItemOwnershipLog.NonMemberWriteRefused(
                _logger, item.ToString(), owner.WorkspaceName, SettingDefinitions.DataStoreOwnerNonMemberWrite, verdict.Value.Setting!.Name));
        }

        if (verdict.Value.Setting is { } setting)
        {
            DataStoreItemOwnershipLog.NonMemberWriteAllowed(
                _logger, caller.UserId, item.ToString(), owner.WorkspaceName, SettingDefinitions.DataStoreOwnerNonMemberWrite, setting.Name);
        }
        else if (verdict.Value.RecordedAs is not null)
        {
            DataStoreItemOwnershipLog.OverrideAllowed(_logger, caller.UserId, item.ToString(), owner.WorkspaceName);
        }

        return GenericResult<DataStoreWritePermit>.Success(new DataStoreWritePermit(
            caller.UserId, verdict.Value.RecordedAs is { } type ? new DataStoreOwnerBypass(owner, type) : null));
    }

    // The one order, for a write of an owned item and for giving standing in its owner: a member does it as one; anyone else who holds the
    // platform's override does it past the owner, and that is recorded; everyone else is answered by the owner's workspace rule and, when it admits
    // them, by the setting for non-members. The override comes before that rule because the rule also admits holders of workspaces:write, the
    // platform's administrators among them, and the override is recorded whatever the setting says.
    private static async Task<IGenericResult<DataStoreOwnerVerdict>> Verdict(DataStoreOwnerFacts facts, CancellationToken cancellationToken)
    {
        var member = await facts.IsMember(cancellationToken).ConfigureAwait(false);
        if (member.IsFailure) return member.ToNewResult<DataStoreOwnerVerdict>();
        if (member.Value) return GenericResult<DataStoreOwnerVerdict>.Success(new DataStoreOwnerVerdict(null, null));

        var overriding = await facts.HoldsOverride(cancellationToken).ConfigureAwait(false);
        if (overriding.IsFailure) return overriding.ToNewResult<DataStoreOwnerVerdict>();
        if (overriding.Value) return await PastTheOwner(facts, cancellationToken).ConfigureAwait(false);

        var admitted = await facts.ByOwnersRule(cancellationToken).ConfigureAwait(false);
        if (admitted.IsFailure) return admitted.ToNewResult<DataStoreOwnerVerdict>();

        var applied = await facts.NonMemberWrite(cancellationToken).ConfigureAwait(false);
        return !applied.IsSuccess || applied.Value is null
            ? applied.ToNewResult<DataStoreOwnerVerdict>()
            : GenericResult<DataStoreOwnerVerdict>.Success(new DataStoreOwnerVerdict(
                applied.Value.Records ? DataStoreOwnerBypassTypes.NonMember : null, applied.Value));
    }

    // The override passes the owner's scope and never the cross-tenant check, which is asked here so a refused change is never recorded.
    private static async Task<IGenericResult<DataStoreOwnerVerdict>> PastTheOwner(DataStoreOwnerFacts facts, CancellationToken cancellationToken)
    {
        var crossTenant = await facts.CrossTenant(cancellationToken).ConfigureAwait(false);
        return crossTenant.IsFailure
            ? crossTenant.ToNewResult<DataStoreOwnerVerdict>()
            : GenericResult<DataStoreOwnerVerdict>.Success(new DataStoreOwnerVerdict(DataStoreOwnerBypassTypes.PlatformOverride, null));
    }

    // The questions of one write, each answered from a read made when it is asked. The owning workspace is read once, as the caller. The setting is
    // the one in force for the store's tenant, which is the owner's: only a workspace of that tenant owns an item of the store.
    private DataStoreWriteFacts AsAsked(IAuthenticationContext caller, Guid storeId, DataStoreItemAddress item)
    {
        IGenericResult<IWorkspaceImplementationConfiguration>? read = null;
        async Task<IGenericResult<IWorkspaceImplementationConfiguration>> Owning(DataStoreItemOwner owner, CancellationToken cancellationToken) =>
            read ??= await _workspaces.Get(owner.WorkspaceId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);

        return new DataStoreWriteFacts(
            async (owner, cancellationToken) =>
            {
                var workspace = await Owning(owner, cancellationToken).ConfigureAwait(false);
                return workspace.IsFailure ? workspace.ToNewResult<bool>() : await IsMember(workspace.Value, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken => HoldsOverride(caller, cancellationToken),
            cancellationToken => _authorization.Authorize(caller, StoreResource, WriteAction, cancellationToken),
            cancellationToken => _stores.PermitWrite(storeId, cancellationToken),
            async (owner, cancellationToken) =>
            {
                var workspace = await Owning(owner, cancellationToken).ConfigureAwait(false);
                return workspace.IsFailure ? workspace : await ByWorkspaceRule(workspace.Value, owner, cancellationToken).ConfigureAwait(false);
            },
            async cancellationToken =>
            {
                var tenant = await _stores.TenantOf(storeId, cancellationToken).ConfigureAwait(false);
                return tenant.IsFailure
                    ? tenant.ToNewResult<IDataStoreNonMemberWrite>()
                    : await _nonMembers.For(tenant.Value, cancellationToken).ConfigureAwait(false);
            });
    }

    // Whether the caller owns the workspace or is a member whose role changes its data stores. A workspace the caller cannot see has no such caller.
    private async Task<IGenericResult<bool>> IsMember(IWorkspaceImplementationConfiguration? workspace, CancellationToken cancellationToken) =>
        workspace is null
            ? GenericResult<bool>.Success(false)
            : await _access.ManagesAsMember(workspace, DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);

    // The override is the platform's: the permission, held by a caller acting in the global tenant. The permission alone would not do, because the
    // Admin role that carries it is shared by every tenant, so each tenant's administrator holds it too.
    private async Task<IGenericResult<bool>> HoldsOverride(IAuthenticationContext caller, CancellationToken cancellationToken) =>
        ActsInGlobalTenant(caller)
            ? await _authorization.Authorize(caller, StoreResource, OverrideOwnerAction, cancellationToken).ConfigureAwait(false)
            : GenericResult<bool>.Success(false);

    // The globalTenant claim is issued only on a token for the global tenant, and is what the platform's scope is read from everywhere.
    private static bool ActsInGlobalTenant(IAuthenticationContext caller) =>
        caller.Claims.TryGetValue(ClaimDefinitions.globalTenant.Name, out var claim)
        && string.Equals(Convert.ToString(claim, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);

    // The owner's workspace rule, and its refusal, for a caller who is no member and holds no override.
    private async Task<IGenericResult> ByWorkspaceRule(
        IWorkspaceImplementationConfiguration? workspace, DataStoreItemOwner owner, CancellationToken cancellationToken)
    {
        if (workspace is null)
            return GenericResult.Failure(DataStoreItemOwnershipLog.WorkspaceNotFound(_logger, owner.WorkspaceName));

        return await _access.MayManageItems(workspace, DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);
    }

    private static IGenericResult<DataStoreWritePermit> Permitted(IAuthenticationContext caller) =>
        GenericResult<DataStoreWritePermit>.Success(new DataStoreWritePermit(caller.UserId, null));

    // The owners of the items' stores, tenant by tenant, only for the items asked about.
    private async Task<IGenericResult<IReadOnlyDictionary<Guid, DataStoreItemOwners>>> OwnersByTenant(
        IReadOnlyList<DataStoreItemReference> items, IReadOnlyDictionary<Guid, Guid> tenants, CancellationToken cancellationToken)
    {
        var owners = new Dictionary<Guid, DataStoreItemOwners>();
        foreach (var group in items.GroupBy(item => tenants[item.StoreId]))
        {
            var asked = group.Select(item => item.PathId)
                .Concat(group.Where(item => item.ContainerId is not null).Select(item => item.ContainerId!.Value))
                .ToHashSet();
            var read = await OwnersIn(group.Key, asked, cancellationToken).ConfigureAwait(false);
            if (read.IsFailure) return read.ToNewResult<IReadOnlyDictionary<Guid, DataStoreItemOwners>>();

            owners[group.Key] = read.Value!;
        }

        return GenericResult<IReadOnlyDictionary<Guid, DataStoreItemOwners>>.Success(owners);
    }

    // The caller's standing in every workspace that owns one of the items: the workspaces read as the caller in one set (one the caller cannot see is
    // absent, and holds nothing), and the caller's roles read once.
    private async Task<IGenericResult<IReadOnlyDictionary<Guid, WorkspaceItemStanding>>> OwningStandings(
        IReadOnlyList<ScopedItem> items, CancellationToken cancellationToken)
    {
        var ids = items.Where(item => item.Owner is not null).Select(item => item.Owner!.WorkspaceId).Distinct().ToList();
        if (ids.Count == 0)
            return await _access.ManageStandings([], DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);

        // One level down: the standing is read from a workspace's members.
        var workspaces = await _workspaces.Get(ids, ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return workspaces.IsFailure
            ? workspaces.ToNewResult<IReadOnlyDictionary<Guid, WorkspaceItemStanding>>()
            : await _access.ManageStandings(workspaces.Value!, DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);
    }

    // What the caller's token says about the store's permission and the override, asked once for all the items.
    private async Task<IGenericResult<(bool StoreWrite, bool Override)>> Permissions(IAuthenticationContext caller, CancellationToken cancellationToken)
    {
        var write = await _authorization.Authorize(caller, StoreResource, WriteAction, cancellationToken).ConfigureAwait(false);
        if (write.IsFailure) return write.ToNewResult<(bool StoreWrite, bool Override)>();

        var overriding = await HoldsOverride(caller, cancellationToken).ConfigureAwait(false);
        return overriding.IsFailure
            ? overriding.ToNewResult<(bool StoreWrite, bool Override)>()
            : GenericResult<(bool StoreWrite, bool Override)>.Success((write.Value, overriding.Value));
    }

    // Each item's answer: the decision asked once for each scope, a tenant's store rule or a workspace's, then read for the item.
    private async Task<IGenericResult<IReadOnlyList<DataStoreItemStanding>>> Answer(
        IAuthenticationContext caller, IReadOnlyList<ScopedItem> items, IReadOnlyDictionary<Guid, WorkspaceItemStanding> standings,
        (bool StoreWrite, bool Override) permissions, CancellationToken cancellationToken)
    {
        var decided = new Dictionary<(Guid Tenant, Guid? Workspace), (bool Allowed, bool ByOverride, bool Recorded)>();
        var settings = new DataStoreNonMemberWriteReads(_nonMembers);
        var answers = new List<DataStoreItemStanding>(items.Count);
        foreach (var item in items)
        {
            var owner = item.Owner;
            var scope = (item.TenantId, owner?.WorkspaceId);
            if (!decided.TryGetValue(scope, out var verdict))
            {
                var facts = AsRead(item, standings, permissions, settings);
                var permit = await Decide(caller, item.Reference.Address, owner, facts, cancellationToken).ConfigureAwait(false);
                if (permit.IsFailure && (settings.Failed || !IsRefusal(permit)))
                {
                    return Undecided(
                        [.. items.Select(asked => asked.Reference)],
                        settings.Failed ? "the setting for writes by non-members" : "the store's cross-tenant setting", permit, cancellationToken);
                }

                verdict = (permit.IsSuccess, permit.IsSuccess && IsOverride(permit.Value!), permit.IsSuccess && permit.Value!.Recorded is not null);
                decided[scope] = verdict;
            }

            answers.Add(StandingOf(item, verdict.Allowed, verdict.ByOverride, verdict.Recorded));
        }

        return GenericResult<IReadOnlyList<DataStoreItemStanding>>.Success(answers);
    }

    private static bool IsOverride(DataStoreWritePermit permit) =>
        ReferenceEquals(permit.Recorded?.Type, DataStoreOwnerBypassTypes.PlatformOverride);

    // The same questions answered from what was read in sets.
    private DataStoreWriteFacts AsRead(
        ScopedItem item, IReadOnlyDictionary<Guid, WorkspaceItemStanding> standings, (bool StoreWrite, bool Override) permissions,
        DataStoreNonMemberWriteReads settings) =>
        new(
            (owner, _) => Task.FromResult(GenericResult<bool>.Success(standings.TryGetValue(owner.WorkspaceId, out var held) && held.AsMember)),
            _ => Task.FromResult(GenericResult<bool>.Success(permissions.Override)),
            _ => Task.FromResult(GenericResult<bool>.Success(permissions.StoreWrite)),
            token => _stores.PermitWriteOf(item.TenantId, token),
            (owner, _) => Task.FromResult(standings.TryGetValue(owner.WorkspaceId, out var held) && held.ByRule
                ? GenericResult.Success()
                : GenericResult.Failure(DataStoreItemOwnershipLog.OwnerRuleRefused(_logger, item.Reference.Address.ToString(), owner.WorkspaceName))),
            cancellationToken => settings.For(item.TenantId, cancellationToken));

    // Setting is for an item with no owner of its own, releasing for one with: both are writes of the item at the scope that decides it now.
    private static DataStoreItemStanding StandingOf(ScopedItem item, bool allowed, bool byOverride, bool recorded)
    {
        var owned = item.Owners.OwnOf(item.Reference.PathId, item.Reference.ContainerId) is not null;
        return new DataStoreItemStanding(item.Owner, allowed && !owned, allowed && owned, byOverride, recorded);
    }

    // A refusal is an answer of the decision; anything else is a question that could not be answered.
    private static bool IsRefusal(IGenericResult result) => FailureCategory.IsForbidden(result);

    // A read the answer needs failed: said under a code of its own, with the failure underneath, and never answered as "may not". A canceled read
    // stays canceled.
    private IGenericResult<IReadOnlyList<DataStoreItemStanding>> Undecided(
        IReadOnlyList<DataStoreItemReference> items, string read, IGenericResult cause, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? cause.ToNewResult<IReadOnlyList<DataStoreItemStanding>>()
            : GenericResult<IReadOnlyList<DataStoreItemStanding>>.Chain(
                DataServiceResultCodes.ByName("CallerRightsNotDecided"), cause, _logger,
                ResultDetails.Create("items", Describe(items), "read", read));

    // The first item and how many more, for a message.
    private static string Describe(IReadOnlyList<DataStoreItemReference> items) =>
        items.Count == 1
            ? string.Concat("'", items[0].Address.ToString(), "'")
            : string.Create(CultureInfo.InvariantCulture, $"'{items[0].Address}' and {items.Count - 1} more");

    // Lending the item is a change of it, decided where its writes are decided now (its path's owner for a container under an owned path, else the
    // store), and an addition to the workspace that takes it.
    private async Task<IGenericResult<DataStoreWritePermit>> MayLend(
        Guid storeId, DataStoreItemAddress item, DataStoreItemOwner? current, IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken)
    {
        var mayChangeItem = await MayWrite(storeId, item, current, cancellationToken).ConfigureAwait(false);
        if (mayChangeItem.IsFailure) return mayChangeItem;

        var mayAdd = await _access.MayAddItems(workspace, DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);
        return mayAdd.IsFailure ? mayAdd.ToNewResult<DataStoreWritePermit>() : mayChangeItem;
    }

    // Writes the Owns row, recording first when the caller takes the item out of the scope of a path owner they are no member of, and the permit says
    // that is recorded.
    private async Task<IGenericResult<WorkspaceResourceConfiguration>> Lend(
        Guid storeId, DataStoreItemAddress item, DataStoreItemTarget target, IWorkspaceImplementationConfiguration workspace, DataStoreWritePermit permit,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<DataStoreRecordedWrite> records = permit.Recorded is { } bypass
            ? [DataStoreRecordedWrite.OfAssign(permit.UserId, bypass, storeId, item, target, workspace)]
            : [];
        var recorded = await _recorded.Record(records, cancellationToken).ConfigureAwait(false);
        if (recorded.IsFailure) return recorded.ToNewResult<WorkspaceResourceConfiguration>();

        var owned = target.Container is { } container
            ? await _owners.Own(workspace, DataContainerItemType.KindName, container.Id, container.Name, cancellationToken).ConfigureAwait(false)
            : await _owners.Own(workspace, DataPathItemType.KindName, target.Path.Id, target.Path.Name, cancellationToken).ConfigureAwait(false);
        return await _recorded.Settle(records, owned).ConfigureAwait(false);
    }

    // The store, path and container an address names, and who owns the store's items. Only Assign and Release ask, both writes, so the caller's tenant is asked as the
    // store is found, before anything is said about its paths, containers or owners (FDW-5598).
    private async Task<IGenericResult<(IDataStoreImplementationConfiguration Store, DataPathConfiguration Path, DataContainerConfiguration? Container, DataStoreItemOwners Owners)>> Find(
        DataStoreItemAddress item, CancellationToken cancellationToken)
    {
        var store = await PermittedDataStore.Find(
            _stores, item.StoreName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (store.IsFailure) return store.ToNewResult<(IDataStoreImplementationConfiguration, DataPathConfiguration, DataContainerConfiguration?, DataStoreItemOwners)>();
        if (store.Value is null)
            return GenericResult<(IDataStoreImplementationConfiguration, DataPathConfiguration, DataContainerConfiguration?, DataStoreItemOwners)>.Failure(
                DataStoreItemOwnershipLog.StoreNotFound(_logger, item.StoreName));

        var path = store.Value.Paths.FirstOrDefault(p => string.Equals(p.Name, item.PathName, StringComparison.OrdinalIgnoreCase));
        if (path is null)
            return GenericResult<(IDataStoreImplementationConfiguration, DataPathConfiguration, DataContainerConfiguration?, DataStoreItemOwners)>.Failure(
                DataStoreItemOwnershipLog.PathNotFound(_logger, item.StoreName, item.PathName));

        DataContainerConfiguration? container = null;
        if (item.ContainerName is { } containerName)
        {
            container = path.Containers.FirstOrDefault(c => string.Equals(c.Name, containerName, StringComparison.OrdinalIgnoreCase));
            if (container is null)
                return GenericResult<(IDataStoreImplementationConfiguration, DataPathConfiguration, DataContainerConfiguration?, DataStoreItemOwners)>.Failure(
                    DataStoreItemOwnershipLog.ContainerNotFound(_logger, item.StoreName, item.PathName, containerName));
        }

        var owners = await Owners(store.Value.Id, cancellationToken).ConfigureAwait(false);
        return owners.IsFailure
            ? owners.ToNewResult<(IDataStoreImplementationConfiguration, DataPathConfiguration, DataContainerConfiguration?, DataStoreItemOwners)>()
            : GenericResult<(IDataStoreImplementationConfiguration, DataPathConfiguration, DataContainerConfiguration?, DataStoreItemOwners)>.Success(
                (store.Value, path, container, owners.Value!));
    }

    // The name of one workspace's organization; a failure when it cannot be read.
    private async Task<IGenericResult<string>> OrganizationName(IWorkspaceImplementationConfiguration workspace, Guid tenantId, CancellationToken cancellationToken)
    {
        var names = await OrganizationNames([workspace.OrganizationId], tenantId, cancellationToken).ConfigureAwait(false);
        if (names.IsFailure) return names.ToNewResult<string>();

        return names.Value!.TryGetValue(workspace.OrganizationId, out var organization)
            ? GenericResult<string>.Success(organization)
            : GenericResult<string>.Failure(OrganizationMissing(workspace));
    }

    // The owners in one tenant, by the owned item's Id, each with its workspace's and organization's names: the owner rows of each kind, then the owning
    // workspaces and their organizations, each in one set read as the tenant. Only the items asked about are kept, when any are given.
    private async Task<IGenericResult<DataStoreItemOwners>> OwnersIn(Guid tenantId, IReadOnlySet<Guid>? asked, CancellationToken cancellationToken)
    {
        var paths = await OwnerRows(DataPathItemType.KindName, tenantId, asked, cancellationToken).ConfigureAwait(false);
        if (paths.IsFailure) return paths.ToNewResult<DataStoreItemOwners>();

        var containers = await OwnerRows(DataContainerItemType.KindName, tenantId, asked, cancellationToken).ConfigureAwait(false);
        if (containers.IsFailure) return containers.ToNewResult<DataStoreItemOwners>();

        var held = await HeldBy([.. paths.Value!.Concat(containers.Value!)], tenantId, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure) return held.ToNewResult<DataStoreItemOwners>();

        return GenericResult<DataStoreItemOwners>.Success(new DataStoreItemOwners(
            tenantId,
            paths.Value!.ToDictionary(row => row.ResourceId, row => held.Value![row.AttachmentId]),
            containers.Value!.ToDictionary(row => row.ResourceId, row => held.Value![row.AttachmentId])));
    }

    // The owner rows of one kind. Two rows for one item fail loud: one owner is the rule, and none is picked.
    private async Task<IGenericResult<IReadOnlyList<WorkspaceResourceOwner>>> OwnerRows(
        string kind, Guid tenantId, IReadOnlySet<Guid>? asked, CancellationToken cancellationToken)
    {
        var rows = await _owners.Owned(kind, tenantId, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure) return rows;

        List<WorkspaceResourceOwner> kept = [.. rows.Value!.Where(row => asked is null || asked.Contains(row.ResourceId))];
        if (kept.GroupBy(row => row.ResourceId).FirstOrDefault(group => group.Count() > 1) is { } twice)
        {
            return GenericResult<IReadOnlyList<WorkspaceResourceOwner>>.Failure(DataStoreItemOwnershipLog.OwnerAmbiguous(
                _logger, string.Concat(kind, " ", twice.Key.ToString("D", CultureInfo.InvariantCulture)), twice.Count()));
        }

        return GenericResult<IReadOnlyList<WorkspaceResourceOwner>>.Success(kept);
    }

    // The owner each row records, by the row's Id. The workspaces and organizations are read as the tenant, so an item shows its owner to anyone who
    // sees the item.
    private async Task<IGenericResult<IReadOnlyDictionary<Guid, DataStoreItemOwner>>> HeldBy(
        IReadOnlyList<WorkspaceResourceOwner> rows, Guid tenantId, CancellationToken cancellationToken)
    {
        var held = new Dictionary<Guid, DataStoreItemOwner>();
        if (rows.Count == 0) return GenericResult<IReadOnlyDictionary<Guid, DataStoreItemOwner>>.Success(held);

        IGenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>> workspaces;
        using (new SystemAuthenticationContextScope(_accessor, tenantId))
        {
            workspaces = await _workspaces.Get(
                [.. rows.Select(row => row.WorkspaceId).Distinct()], ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        }

        if (workspaces.IsFailure) return workspaces.ToNewResult<IReadOnlyDictionary<Guid, DataStoreItemOwner>>();

        var organizations = await OrganizationNames([.. workspaces.Value!.Select(workspace => workspace.OrganizationId).Distinct()], tenantId, cancellationToken).ConfigureAwait(false);
        if (organizations.IsFailure) return organizations.ToNewResult<IReadOnlyDictionary<Guid, DataStoreItemOwner>>();

        var byId = workspaces.Value!.ToDictionary(workspace => workspace.Id);
        foreach (var row in rows)
        {
            if (!byId.TryGetValue(row.WorkspaceId, out var workspace))
            {
                return GenericResult<IReadOnlyDictionary<Guid, DataStoreItemOwner>>.Failure(DataStoreItemOwnershipLog.OwnerWorkspaceMissing(
                    _logger, row.ResourceId.ToString("D", CultureInfo.InvariantCulture), row.WorkspaceId.ToString("D", CultureInfo.InvariantCulture)));
            }

            if (!organizations.Value!.TryGetValue(workspace.OrganizationId, out var organization))
                return GenericResult<IReadOnlyDictionary<Guid, DataStoreItemOwner>>.Failure(OrganizationMissing(workspace));

            held[row.AttachmentId] = new DataStoreItemOwner(workspace.Id, workspace.Name, workspace.OrganizationId, organization, row.AttachmentId, ThroughPath: false);
        }

        return GenericResult<IReadOnlyDictionary<Guid, DataStoreItemOwner>>.Success(held);
    }

    // The names of organizations of one tenant, by their Id, in one read made as the tenant.
    private async Task<IGenericResult<IReadOnlyDictionary<Guid, string>>> OrganizationNames(
        IReadOnlyCollection<Guid> organizationIds, Guid tenantId, CancellationToken cancellationToken)
    {
        IGenericResult<IReadOnlyList<IOrganizationImplementationConfiguration>> read;
        using (new SystemAuthenticationContextScope(_accessor, tenantId))
        {
            read = await _organizations.Get(
                organizationIds, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        }

        return read.IsFailure
            ? read.ToNewResult<IReadOnlyDictionary<Guid, string>>()
            : GenericResult<IReadOnlyDictionary<Guid, string>>.Success(read.Value!.ToDictionary(organization => organization.Id, organization => organization.Name));
    }

    private IGenericMessage OrganizationMissing(IWorkspaceImplementationConfiguration workspace) =>
        DataStoreItemOwnershipLog.OwnerOrganizationMissing(_logger, workspace.Name, workspace.OrganizationId.ToString("D", CultureInfo.InvariantCulture));

    // One item asked about, with the tenant of its store and the owners read in that tenant.
    private sealed record ScopedItem(DataStoreItemReference Reference, Guid TenantId, DataStoreItemOwners Owners)
    {
        public DataStoreItemOwner? Owner => Owners.Of(Reference.PathId, Reference.ContainerId);
    }
}
