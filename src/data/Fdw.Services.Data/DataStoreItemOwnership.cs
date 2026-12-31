using Fdw.MessageLogging;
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
        _recorded = new DataStoreRecordedWriteAudit(audit, _logger.ForOwner<DataStoreRecordedWriteAudit>());
        _nonMembers = new DataStoreNonMemberWriteSetting(settings, _logger);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataStoreItemOwners>> Owners(Guid storeId, CancellationToken cancellationToken = default)
    {
        var tenant = await _stores.TenantOf(storeId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue)) return tenant.PassUp<DataStoreItemOwners>();

        return await OwnersIn(tenantValue, null, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataStoreWritePermit>> MayWrite(
        Guid storeId, DataStoreItemAddress item, DataStoreItemOwner? owner, CancellationToken cancellationToken = default)
    {
        if (_accessor.Current is not { IsAuthenticated: true } caller)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.CallerUnresolved(_logger, item.ToString()));

        return await Decide(caller, item, owner, AsAsked(caller, storeId, item), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataStoreWritePermit>> MayWriteAsRun(
        Guid storeId, DataStoreItemAddress item, DataStoreItemOwner? owner, CancellationToken cancellationToken = default)
    {
        if (_accessor.Current is not { IsAuthenticated: true } caller)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.CallerUnresolved(_logger, item.ToString()));

        // The one place a run differs from a change of the item (FDW-8482): the owning workspace's own rule, which asks the permission workspaces:write
        // of a non-member, is not asked, so the setting for writes by non-members decides alone. To ask it of a run too, answer it as MayWrite does.
        var facts = AsAsked(caller, storeId, item) with { ByOwnersRule = (_, _) => Task.FromResult(Result.Succeeded()) };
        return await Decide(caller, item, owner, facts, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataStoreStandingPermit>> MayGiveStanding(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        if (_accessor.Current is not { IsAuthenticated: true } caller)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.CallerUnresolved(_logger, workspace.Name));

        if (workspace.TenantId is not { } tenantId)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.ReleasingWorkspaceWithoutTenant(_logger, workspace.Name));

        // The workspace's own rule for the change was asked by what makes it, before this: who may add a member, change a role, approve a request or
        // change how one joins is that rule's. This asks what it does not.
        var verdict = await Verdict(
            new DataStoreOwnerFacts(
                token => _access.StandsAsMember(workspace, DataStoreItemType.KindName, token),
                token => HoldsOverride(caller, token),
                token => _stores.PermitWriteOf(tenantId, token),
                _ => Task.FromResult(Result.Succeeded()),
                token => _nonMembers.For(tenantId, token)),
            cancellationToken).ConfigureAwait(false);
        if (!verdict.HasSucceeded(out var verdictValue) || verdictValue is null) return verdict.PassUp<DataStoreStandingPermit>();

        if (verdictValue.Refused)
        {
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.StandingRefused(
                _logger, workspace.Name, SettingDefinitions.DataStoreOwnerNonMemberWrite, verdictValue.Setting!.Name));
        }

        return Result<DataStoreStandingPermit>.Succeeded(new DataStoreStandingPermit(caller.UserId, verdictValue.RecordedAs));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<DataStoreItemStanding>>> Standings(
        IReadOnlyList<DataStoreItemReference> items, CancellationToken cancellationToken = default)
    {
        if (items.Count == 0) return Result<IReadOnlyList<DataStoreItemStanding>>.Succeeded([]);

        if (_accessor.Current is not { IsAuthenticated: true } caller)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.CallerUnresolved(_logger, Describe(items)));

        var tenants = await _stores.TenantsOf([.. items.Select(item => item.StoreId).Distinct()], cancellationToken).ConfigureAwait(false);
        if (!tenants.HasSucceeded(out var tenantsValue)) return Undecided(items, "the data stores' tenants", tenants.PassUp(), cancellationToken);

        var owners = await OwnersByTenant(items, tenantsValue!, cancellationToken).ConfigureAwait(false);
        if (!owners.HasSucceeded(out var ownersValue)) return Undecided(items, "the owners", owners.PassUp(), cancellationToken);

        var scoped = items.Select(item => new ScopedItem(
            item, tenantsValue![item.StoreId], ownersValue![tenantsValue[item.StoreId]])).ToList();
        var standings = await OwningStandings(scoped, cancellationToken).ConfigureAwait(false);
        if (!standings.HasSucceeded(out var standingsValue)) return Undecided(items, "your standing in the owning workspaces", standings.PassUp(), cancellationToken);

        var permissions = await Permissions(caller, cancellationToken).ConfigureAwait(false);
        if (!permissions.HasSucceeded(out var permissionsValue)) return Undecided(items, "your permissions", permissions.PassUp(), cancellationToken);

        return await Answer(caller, scoped, standingsValue!, permissionsValue, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataStoreItemOwner>> Assign(DataStoreItemAddress item, string workspaceName, CancellationToken cancellationToken = default)
    {
        var found = await Find(item, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<DataStoreItemOwner>();
        var (store, path, container, owners) = foundValue;

        var workspace = await _workspaces.Get(workspaceName, cancellationToken).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<DataStoreItemOwner>();
        if (workspaceValue is null)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.WorkspaceNotFound(_logger, workspaceName));

        // The same owner again is the state asked for; another owner must release it first, so one item never has two.
        if (owners.OwnOf(path, container) is { } current)
        {
            return current.WorkspaceId == workspaceValue.Id
                ? Result<DataStoreItemOwner>.Succeeded(current)
                : Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.OwnedByAnother(_logger, item.ToString(), current.WorkspaceName));
        }

        if (workspaceValue.TenantId != owners.TenantId)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.WorkspaceNotInStoreTenant(_logger, item.ToString(), workspaceName));

        var permitted = await MayLend(store.Id, item, owners.Of(path, container), workspaceValue, cancellationToken).ConfigureAwait(false);
        if (!permitted.HasSucceeded(out var permittedValue)) return permitted.PassUp<DataStoreItemOwner>();

        // Read before the write, so an owner that is recorded is always one that can be shown.
        var organization = await OrganizationName(workspaceValue, owners.TenantId, cancellationToken).ConfigureAwait(false);
        if (!organization.HasSucceeded(out var organizationValue)) return organization.PassUp<DataStoreItemOwner>();

        var owned = await Lend(store.Id, item, new DataStoreItemTarget(path, container), workspaceValue, permittedValue!, cancellationToken).ConfigureAwait(false);
        if (!owned.HasSucceeded(out var ownedValue)) return owned.PassUp<DataStoreItemOwner>();

        DataStoreItemOwnershipLog<DataStoreItemOwnership>.OwnerAssigned(_logger, item.ToString(), workspaceValue.Name);
        return Result<DataStoreItemOwner>.Succeeded(new DataStoreItemOwner(workspaceValue.Id, workspaceValue.Name, workspaceValue.OrganizationId, organizationValue!, ownedValue!.Id, ThroughPath: false));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Release(DataStoreItemAddress item, CancellationToken cancellationToken = default)
    {
        var found = await Find(item, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp();
        var (store, path, container, owners) = foundValue;

        if (owners.OwnOf(path, container) is not { } owner)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.NotOwned(_logger, item.ToString()));

        // Decided at the owner's scope, as every write of the item is: the store's administrators release an owned item only as that scope or the
        // platform administrator's override allows, and a non-member that scope admits only as the setting for non-member writes allows.
        var permitted = await MayWrite(store.Id, item, owner, cancellationToken).ConfigureAwait(false);
        if (!permitted.HasSucceeded(out var permittedValue)) return permitted.PassUp();

        var target = new DataStoreItemTarget(path, container);
        IReadOnlyList<DataStoreRecordedWrite> records = permittedValue!.Recorded is { } bypass
            ? [DataStoreRecordedWrite.OfRelease(permittedValue.UserId, bypass, store.Id, item, target)]
            : [];
        var recorded = await _recorded.Record(records, cancellationToken).ConfigureAwait(false);
        if (!recorded.IsSuccess) return recorded;

        var released = await _recorded.Settle(records, await _owners.Release(
            new WorkspaceResourceOwner(owner.AttachmentId, container is null ? path.Id : container.Id, owner.WorkspaceId), cancellationToken).ConfigureAwait(false))
            .ConfigureAwait(false);
        if (!released.IsSuccess) return released;

        DataStoreItemOwnershipLog<DataStoreItemOwnership>.OwnerReleased(_logger, item.ToString(), owner.WorkspaceName);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RecordLend(
        Guid storeId, DataStoreItemAddress item, DataPathConfiguration path, DataContainerConfiguration? container,
        IWorkspaceImplementationConfiguration workspace, DataStoreWritePermit permit, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DataStoreRecordedWrite> records = permit.Recorded is { } bypass
            ? [DataStoreRecordedWrite.OfAssign(permit.UserId, bypass, storeId, item, new DataStoreItemTarget(path, container), workspace)]
            : [];
        return await _recorded.Record(records, cancellationToken).ConfigureAwait(false);
    }

    // The one decision of a write, whoever asks it and however its questions are answered.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<DataStoreWritePermit>> Decide(
        IAuthenticationContext caller, DataStoreItemAddress item, DataStoreItemOwner? owner, DataStoreWriteFacts facts, CancellationToken cancellationToken) =>
        owner is null
            ? DecideUnowned(caller, item, facts, cancellationToken)
            : DecideOwned(caller, item, owner, facts, cancellationToken);

    // An item nobody owns is decided by the store's rule: the permission, then the cross-tenant check.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataStoreWritePermit>> DecideUnowned(
        IAuthenticationContext caller, DataStoreItemAddress item, DataStoreWriteFacts facts, CancellationToken cancellationToken)
    {
        DataStoreItemOwnershipLog<DataStoreItemOwnership>.WriteDecidedAt(_logger, item.ToString(), "its data store");
        var permitted = await facts.HoldsStoreWrite(cancellationToken).ConfigureAwait(false);
        if (!permitted.HasSucceeded(out var permittedValue)) return permitted.PassUp<DataStoreWritePermit>();
        if (!permittedValue)
        {
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.StorePermissionMissing(_logger, item.ToString(), string.Concat(StoreResource, ":", WriteAction)));
        }

        var crossTenant = await facts.CrossTenant(cancellationToken).ConfigureAwait(false);
        return !crossTenant.IsSuccess ? crossTenant.PassUp<DataStoreWritePermit>() : Permitted(caller);
    }

    // An owned item, asked of the one verdict about its owner.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataStoreWritePermit>> DecideOwned(
        IAuthenticationContext caller, DataStoreItemAddress item, DataStoreItemOwner owner, DataStoreWriteFacts facts, CancellationToken cancellationToken)
    {
        DataStoreItemOwnershipLog<DataStoreItemOwnership>.WriteDecidedAt(_logger, item.ToString(), string.Concat("workspace '", owner.WorkspaceName, "'"));
        var verdict = await Verdict(
            new DataStoreOwnerFacts(
                token => facts.IsMember(owner, token), facts.HoldsOverride, facts.CrossTenant, token => facts.ByOwnersRule(owner, token),
                facts.NonMemberWrite),
            cancellationToken).ConfigureAwait(false);
        if (!verdict.HasSucceeded(out var verdictValue) || verdictValue is null) return verdict.PassUp<DataStoreWritePermit>();

        if (verdictValue.Refused)
        {
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.NonMemberWriteRefused(
                _logger, item.ToString(), owner.WorkspaceName, SettingDefinitions.DataStoreOwnerNonMemberWrite, verdictValue.Setting!.Name));
        }

        if (verdictValue.Setting is { } setting)
        {
            DataStoreItemOwnershipLog<DataStoreItemOwnership>.NonMemberWriteAllowed(
                _logger, caller.UserId, item.ToString(), owner.WorkspaceName, SettingDefinitions.DataStoreOwnerNonMemberWrite, setting.Name);
        }
        else if (verdictValue.RecordedAs is not null)
        {
            DataStoreItemOwnershipLog<DataStoreItemOwnership>.OverrideAllowed(_logger, caller.UserId, item.ToString(), owner.WorkspaceName);
        }

        return Result<DataStoreWritePermit>.Succeeded(new DataStoreWritePermit(
            caller.UserId, verdictValue.RecordedAs is { } type ? new DataStoreOwnerBypass(owner, type) : null));
    }

    // The one order, for a write of an owned item and for giving standing in its owner: a member does it as one; anyone else who holds the
    // platform's override does it past the owner, and that is recorded; everyone else is answered by the owner's workspace rule and, when it admits
    // them, by the setting for non-members. The override comes before that rule because the rule also admits holders of workspaces:write, the
    // platform's administrators among them, and the override is recorded whatever the setting says.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<DataStoreOwnerVerdict>> Verdict(DataStoreOwnerFacts facts, CancellationToken cancellationToken)
    {
        var member = await facts.IsMember(cancellationToken).ConfigureAwait(false);
        if (!member.HasSucceeded(out var memberValue)) return member.PassUp<DataStoreOwnerVerdict>();
        if (memberValue) return Result<DataStoreOwnerVerdict>.Succeeded(new DataStoreOwnerVerdict(null, null));

        var overriding = await facts.HoldsOverride(cancellationToken).ConfigureAwait(false);
        if (!overriding.HasSucceeded(out var overridingValue)) return overriding.PassUp<DataStoreOwnerVerdict>();
        if (overridingValue) return await PastTheOwner(facts, cancellationToken).ConfigureAwait(false);

        var admitted = await facts.ByOwnersRule(cancellationToken).ConfigureAwait(false);
        if (!admitted.IsSuccess) return admitted.PassUp<DataStoreOwnerVerdict>();

        var applied = await facts.NonMemberWrite(cancellationToken).ConfigureAwait(false);
        return !applied.HasSucceeded(out var appliedValue) || appliedValue is null
            ? applied.PassUp<DataStoreOwnerVerdict>()
            : Result<DataStoreOwnerVerdict>.Succeeded(new DataStoreOwnerVerdict(
                appliedValue.Records ? DataStoreOwnerBypassTypes.NonMember : null, appliedValue));
    }

    // The override passes the owner's scope and never the cross-tenant check, which is asked here so a refused change is never recorded.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<DataStoreOwnerVerdict>> PastTheOwner(DataStoreOwnerFacts facts, CancellationToken cancellationToken)
    {
        var crossTenant = await facts.CrossTenant(cancellationToken).ConfigureAwait(false);
        return !crossTenant.IsSuccess
            ? crossTenant.PassUp<DataStoreOwnerVerdict>()
            : Result<DataStoreOwnerVerdict>.Succeeded(new DataStoreOwnerVerdict(DataStoreOwnerBypassTypes.PlatformOverride, null));
    }

    // The questions of one write, each answered from a read made when it is asked. The owning workspace is read once, as the caller. The setting is
    // the one in force for the store's tenant, which is the owner's: only a workspace of that tenant owns an item of the store.
    private DataStoreWriteFacts AsAsked(IAuthenticationContext caller, Guid storeId, DataStoreItemAddress item)
    {
        Result<IWorkspaceImplementationConfiguration>? read = null;
        [ReturnsResultCodeRange(20000, 139999)]
        [ReturnsResultCodeRange(150000, 159999)]
        async Task<Result<IWorkspaceImplementationConfiguration>> Owning(DataStoreItemOwner owner, CancellationToken cancellationToken) =>
            read ??= await _workspaces.Get(owner.WorkspaceId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);

        return new DataStoreWriteFacts(
            async (owner, cancellationToken) =>
            {
                var workspace = await Owning(owner, cancellationToken).ConfigureAwait(false);
                return !workspace.HasSucceeded(out var workspaceValue) ? workspace.PassUp<bool>() : await IsMember(workspaceValue, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken => HoldsOverride(caller, cancellationToken),
            cancellationToken => _authorization.Authorize(caller, StoreResource, WriteAction, cancellationToken),
            cancellationToken => _stores.PermitWrite(storeId, cancellationToken),
            async (owner, cancellationToken) =>
            {
                var workspace = await Owning(owner, cancellationToken).ConfigureAwait(false);
                return !workspace.HasSucceeded(out var workspaceValue) ? workspace.PassUp() : await ByWorkspaceRule(workspaceValue, owner, cancellationToken).ConfigureAwait(false);
            },
            async cancellationToken =>
            {
                var tenant = await _stores.TenantOf(storeId, cancellationToken).ConfigureAwait(false);
                return !tenant.HasSucceeded(out var tenantValue)
                    ? tenant.PassUp<IDataStoreNonMemberWrite>()
                    : await _nonMembers.For(tenantValue, cancellationToken).ConfigureAwait(false);
            });
    }

    // Whether the caller owns the workspace or is a member whose role changes its data stores. A workspace the caller cannot see has no such caller.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> IsMember(IWorkspaceImplementationConfiguration? workspace, CancellationToken cancellationToken) =>
        workspace is null
            ? Result<bool>.Succeeded(false)
            : await _access.ManagesAsMember(workspace, DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);

    // The override is the platform's: the permission, held by a caller acting in the global tenant. The permission alone would not do, because the
    // Admin role that carries it is shared by every tenant, so each tenant's administrator holds it too.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> HoldsOverride(IAuthenticationContext caller, CancellationToken cancellationToken) =>
        ActsInGlobalTenant(caller)
            ? await _authorization.Authorize(caller, StoreResource, OverrideOwnerAction, cancellationToken).ConfigureAwait(false)
            : Result<bool>.Succeeded(false);

    // The globalTenant claim is issued only on a token for the global tenant, and is what the platform's scope is read from everywhere.
    private static bool ActsInGlobalTenant(IAuthenticationContext caller) =>
        caller.Claims.TryGetValue(ClaimDefinitions.globalTenant.Name, out var claim)
        && string.Equals(Convert.ToString(claim, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);

    // The owner's workspace rule, and its refusal, for a caller who is no member and holds no override.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ByWorkspaceRule(
        IWorkspaceImplementationConfiguration? workspace, DataStoreItemOwner owner, CancellationToken cancellationToken)
    {
        if (workspace is null)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.WorkspaceNotFound(_logger, owner.WorkspaceName));

        return await _access.MayManageItems(workspace, DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodes]
    private static Result<DataStoreWritePermit> Permitted(IAuthenticationContext caller) =>
        Result<DataStoreWritePermit>.Succeeded(new DataStoreWritePermit(caller.UserId, null));

    // The owners of the items' stores, tenant by tenant, only for the items asked about.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, DataStoreItemOwners>>> OwnersByTenant(
        IReadOnlyList<DataStoreItemReference> items, IReadOnlyDictionary<Guid, Guid> tenants, CancellationToken cancellationToken)
    {
        var owners = new Dictionary<Guid, DataStoreItemOwners>();
        foreach (var group in items.GroupBy(item => tenants[item.StoreId]))
        {
            var asked = group.Select(item => item.PathId)
                .Concat(group.Where(item => item.ContainerId is not null).Select(item => item.ContainerId!.Value))
                .ToHashSet();
            var read = await OwnersIn(group.Key, asked, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue)) return read.PassUp<IReadOnlyDictionary<Guid, DataStoreItemOwners>>();

            owners[group.Key] = readValue!;
        }

        return Result<IReadOnlyDictionary<Guid, DataStoreItemOwners>>.Succeeded(owners);
    }

    // The caller's standing in every workspace that owns one of the items: the workspaces read as the caller in one set (one the caller cannot see is
    // absent, and holds nothing), and the caller's roles read once.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, WorkspaceItemStanding>>> OwningStandings(
        IReadOnlyList<ScopedItem> items, CancellationToken cancellationToken)
    {
        var ids = items.Where(item => item.Owner is not null).Select(item => item.Owner!.WorkspaceId).Distinct().ToList();
        if (ids.Count == 0)
            return await _access.ManageStandings([], DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);

        // One level down: the standing is read from a workspace's members.
        var workspaces = await _workspaces.Get(ids, ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return !workspaces.HasSucceeded(out var workspacesValue)
            ? workspaces.PassUp<IReadOnlyDictionary<Guid, WorkspaceItemStanding>>()
            : await _access.ManageStandings(workspacesValue!, DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);
    }

    // What the caller's token says about the store's permission and the override, asked once for all the items.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(bool StoreWrite, bool Override)>> Permissions(IAuthenticationContext caller, CancellationToken cancellationToken)
    {
        var write = await _authorization.Authorize(caller, StoreResource, WriteAction, cancellationToken).ConfigureAwait(false);
        if (!write.HasSucceeded(out var writeValue)) return write.PassUp<(bool StoreWrite, bool Override)>();

        var overriding = await HoldsOverride(caller, cancellationToken).ConfigureAwait(false);
        return !overriding.HasSucceeded(out var overridingValue)
            ? overriding.PassUp<(bool StoreWrite, bool Override)>()
            : Result<(bool StoreWrite, bool Override)>.Succeeded((writeValue, overridingValue));
    }

    // Each item's answer: the decision asked once for each scope, a tenant's store rule or a workspace's, then read for the item.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<DataStoreItemStanding>>> Answer(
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
                // A cancelled decision passes up whole: it is neither a refusal nor a decision that could not be read.
                if (permit.IsCancelled)
                    return permit.PassUp<IReadOnlyList<DataStoreItemStanding>>();
                if (permit.IsCancelled) return permit.PassUp<IReadOnlyList<DataStoreItemStanding>>();

                if (permit.IsFailure && (settings.Failed || !IsRefusal(permit.WithoutValue())))
                {
                    return Undecided(
                        [.. items.Select(asked => asked.Reference)],
                        settings.Failed ? "the setting for writes by non-members" : "the store's cross-tenant setting", permit.WithoutValue(), cancellationToken);
                }

                verdict = (permit.IsSuccess, permit.HasSucceeded(out var permitValue) && IsOverride(permitValue!), permit.IsSuccess && permitValue!.Recorded is not null);
                decided[scope] = verdict;
            }

            answers.Add(StandingOf(item, verdict.Allowed, verdict.ByOverride, verdict.Recorded));
        }

        return Result<IReadOnlyList<DataStoreItemStanding>>.Succeeded(answers);
    }

    private static bool IsOverride(DataStoreWritePermit permit) =>
        ReferenceEquals(permit.Recorded?.Type, DataStoreOwnerBypassTypes.PlatformOverride);

    // The same questions answered from what was read in sets.
    private DataStoreWriteFacts AsRead(
        ScopedItem item, IReadOnlyDictionary<Guid, WorkspaceItemStanding> standings, (bool StoreWrite, bool Override) permissions,
        DataStoreNonMemberWriteReads settings) =>
        new(
            (owner, _) => Task.FromResult(Result<bool>.Succeeded(standings.TryGetValue(owner.WorkspaceId, out var held) && held.AsMember)),
            _ => Task.FromResult(Result<bool>.Succeeded(permissions.Override)),
            _ => Task.FromResult(Result<bool>.Succeeded(permissions.StoreWrite)),
            token => _stores.PermitWriteOf(item.TenantId, token),
            (owner, _) => Task.FromResult(standings.TryGetValue(owner.WorkspaceId, out var held) && held.ByRule
                ? Result.Succeeded()
                : Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.OwnerRuleRefused(_logger, item.Reference.Address.ToString(), owner.WorkspaceName))),
            cancellationToken => settings.For(item.TenantId, cancellationToken));

    // Setting is for an item with no owner of its own, releasing for one with: both are writes of the item at the scope that decides it now.
    private static DataStoreItemStanding StandingOf(ScopedItem item, bool allowed, bool byOverride, bool recorded)
    {
        var owned = item.Owners.OwnOf(item.Reference.PathId, item.Reference.ContainerId) is not null;
        return new DataStoreItemStanding(item.Owner, allowed && !owned, allowed && owned, byOverride, recorded);
    }

    // A refusal is an answer of the decision; anything else is a question that could not be answered.
    private static bool IsRefusal(Result result) => FailureCategory.IsForbidden(result);

    // A read the answer needs failed: said under a code of its own, with the failure underneath, and never answered as "may not". A canceled read
    // stays canceled.
    [ReturnsResultCodes(71763, 91010)]
    [ReturnsCodesOfArgument(nameof(cause))]
    private Result<IReadOnlyList<DataStoreItemStanding>> Undecided(
        IReadOnlyList<DataStoreItemReference> items, string read, Result cause, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? cause.PassUp<IReadOnlyList<DataStoreItemStanding>>()
            : cause.Chain(DataServiceResultCodes.ByName("CallerRightsNotDecided"), _logger, ResultDetails.Create("items", Describe(items), "read", read)).PassUp<IReadOnlyList<DataStoreItemStanding>>();

    // The first item and how many more, for a message.
    private static string Describe(IReadOnlyList<DataStoreItemReference> items) =>
        items.Count == 1
            ? string.Concat("'", items[0].Address.ToString(), "'")
            : string.Create(CultureInfo.InvariantCulture, $"'{items[0].Address}' and {items.Count - 1} more");

    // Lending the item is a change of it, decided where its writes are decided now (its path's owner for a container under an owned path, else the
    // store), and an addition to the workspace that takes it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataStoreWritePermit>> MayLend(
        Guid storeId, DataStoreItemAddress item, DataStoreItemOwner? current, IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken)
    {
        var mayChangeItem = await MayWrite(storeId, item, current, cancellationToken).ConfigureAwait(false);
        if (!mayChangeItem.HasSucceeded(out _)) return mayChangeItem;

        var mayAdd = await _access.MayAddItems(workspace, DataStoreItemType.KindName, cancellationToken).ConfigureAwait(false);
        return !mayAdd.IsSuccess ? mayAdd.PassUp<DataStoreWritePermit>() : mayChangeItem;
    }

    // Writes the Owns row, recording first when the caller takes the item out of the scope of a path owner they are no member of, and the permit says
    // that is recorded.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WorkspaceResourceConfiguration>> Lend(
        Guid storeId, DataStoreItemAddress item, DataStoreItemTarget target, IWorkspaceImplementationConfiguration workspace, DataStoreWritePermit permit,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<DataStoreRecordedWrite> records = permit.Recorded is { } bypass
            ? [DataStoreRecordedWrite.OfAssign(permit.UserId, bypass, storeId, item, target, workspace)]
            : [];
        var recorded = await _recorded.Record(records, cancellationToken).ConfigureAwait(false);
        if (!recorded.IsSuccess) return recorded.PassUp<WorkspaceResourceConfiguration>();

        var owned = target.Container is { } container
            ? await _owners.Own(workspace, DataContainerItemType.KindName, container.Id, container.Name, cancellationToken).ConfigureAwait(false)
            : await _owners.Own(workspace, DataPathItemType.KindName, target.Path.Id, target.Path.Name, cancellationToken).ConfigureAwait(false);
        return await _recorded.Settle(records, owned).ConfigureAwait(false);
    }

    // The store, path and container an address names, and who owns the store's items. Only Assign and Release ask, both writes, so the caller's tenant is asked as the
    // store is found, before anything is said about its paths, containers or owners (FDW-5598).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(IDataStoreImplementationConfiguration Store, DataPathConfiguration Path, DataContainerConfiguration? Container, DataStoreItemOwners Owners)>> Find(
        DataStoreItemAddress item, CancellationToken cancellationToken)
    {
        var store = await PermittedDataStore.Find(
            _stores, item.StoreName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue)) return store.PassUp<(IDataStoreImplementationConfiguration, DataPathConfiguration, DataContainerConfiguration?, DataStoreItemOwners)>();
        if (storeValue is null)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.StoreNotFound(_logger, item.StoreName));

        var path = storeValue.Paths.FirstOrDefault(p => string.Equals(p.Name, item.PathName, StringComparison.OrdinalIgnoreCase));
        if (path is null)
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.PathNotFound(_logger, item.StoreName, item.PathName));

        DataContainerConfiguration? container = null;
        if (item.ContainerName is { } containerName)
        {
            container = path.Containers.FirstOrDefault(c => string.Equals(c.Name, containerName, StringComparison.OrdinalIgnoreCase));
            if (container is null)
                return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.ContainerNotFound(_logger, item.StoreName, item.PathName, containerName));
        }

        var owners = await Owners(storeValue.Id, cancellationToken).ConfigureAwait(false);
        return !owners.HasSucceeded(out var ownersValue)
            ? owners.PassUp<(IDataStoreImplementationConfiguration, DataPathConfiguration, DataContainerConfiguration?, DataStoreItemOwners)>()
            : Result<(IDataStoreImplementationConfiguration, DataPathConfiguration, DataContainerConfiguration?, DataStoreItemOwners)>.Succeeded((storeValue, path, container, ownersValue!));
    }

    // The name of one workspace's organization; a failure when it cannot be read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<string>> OrganizationName(IWorkspaceImplementationConfiguration workspace, Guid tenantId, CancellationToken cancellationToken)
    {
        var names = await OrganizationNames([workspace.OrganizationId], tenantId, cancellationToken).ConfigureAwait(false);
        if (!names.HasSucceeded(out var namesValue)) return names.PassUp<string>();

        return namesValue!.TryGetValue(workspace.OrganizationId, out var organization)
            ? Result<string>.Succeeded(organization)
            : Failure.From(OrganizationMissing(workspace));
    }

    // The owners in one tenant, by the owned item's Id, each with its workspace's and organization's names: the owner rows of each kind, then the owning
    // workspaces and their organizations, each in one set read as the tenant. Only the items asked about are kept, when any are given.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataStoreItemOwners>> OwnersIn(Guid tenantId, IReadOnlySet<Guid>? asked, CancellationToken cancellationToken)
    {
        var paths = await OwnerRows(DataPathItemType.KindName, tenantId, asked, cancellationToken).ConfigureAwait(false);
        if (!paths.HasSucceeded(out var pathsValue)) return paths.PassUp<DataStoreItemOwners>();

        var containers = await OwnerRows(DataContainerItemType.KindName, tenantId, asked, cancellationToken).ConfigureAwait(false);
        if (!containers.HasSucceeded(out var containersValue)) return containers.PassUp<DataStoreItemOwners>();

        var held = await HeldBy([.. pathsValue!.Concat(containersValue!)], tenantId, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue)) return held.PassUp<DataStoreItemOwners>();

        return Result<DataStoreItemOwners>.Succeeded(new DataStoreItemOwners(
            tenantId,
            pathsValue!.ToDictionary(row => row.ResourceId, row => heldValue![row.AttachmentId]),
            containersValue!.ToDictionary(row => row.ResourceId, row => heldValue![row.AttachmentId])));
    }

    // The owner rows of one kind. Two rows for one item fail loud: one owner is the rule, and none is picked.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<WorkspaceResourceOwner>>> OwnerRows(
        string kind, Guid tenantId, IReadOnlySet<Guid>? asked, CancellationToken cancellationToken)
    {
        var rows = await _owners.Owned(kind, tenantId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue)) return rows;

        List<WorkspaceResourceOwner> kept = [.. rowsValue!.Where(row => asked is null || asked.Contains(row.ResourceId))];
        if (kept.GroupBy(row => row.ResourceId).FirstOrDefault(group => group.Count() > 1) is { } twice)
        {
            return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.OwnerAmbiguous(
                _logger, string.Concat(kind, " ", twice.Key.ToString("D", CultureInfo.InvariantCulture)), twice.Count()));
        }

        return Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded(kept);
    }

    // The owner each row records, by the row's Id. The workspaces and organizations are read as the tenant, so an item shows its owner to anyone who
    // sees the item.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, DataStoreItemOwner>>> HeldBy(
        IReadOnlyList<WorkspaceResourceOwner> rows, Guid tenantId, CancellationToken cancellationToken)
    {
        var held = new Dictionary<Guid, DataStoreItemOwner>();
        if (rows.Count == 0) return Result<IReadOnlyDictionary<Guid, DataStoreItemOwner>>.Succeeded(held);

        Result<IReadOnlyList<IWorkspaceImplementationConfiguration>> workspaces;
        using (new SystemAuthenticationContextScope(_accessor, tenantId))
        {
            workspaces = await _workspaces.Get(
                [.. rows.Select(row => row.WorkspaceId).Distinct()], ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        }

        if (!workspaces.HasSucceeded(out var workspacesValue)) return workspaces.PassUp<IReadOnlyDictionary<Guid, DataStoreItemOwner>>();

        var organizations = await OrganizationNames([.. workspacesValue!.Select(workspace => workspace.OrganizationId).Distinct()], tenantId, cancellationToken).ConfigureAwait(false);
        if (!organizations.HasSucceeded(out var organizationsValue)) return organizations.PassUp<IReadOnlyDictionary<Guid, DataStoreItemOwner>>();

        var byId = workspacesValue!.ToDictionary(workspace => workspace.Id);
        foreach (var row in rows)
        {
            if (!byId.TryGetValue(row.WorkspaceId, out var workspace))
            {
                return Failure.From(DataStoreItemOwnershipLog<DataStoreItemOwnership>.OwnerWorkspaceMissing(
                    _logger, row.ResourceId.ToString("D", CultureInfo.InvariantCulture), row.WorkspaceId.ToString("D", CultureInfo.InvariantCulture)));
            }

            if (!organizationsValue!.TryGetValue(workspace.OrganizationId, out var organization))
                return Failure.From(OrganizationMissing(workspace));

            held[row.AttachmentId] = new DataStoreItemOwner(workspace.Id, workspace.Name, workspace.OrganizationId, organization, row.AttachmentId, ThroughPath: false);
        }

        return Result<IReadOnlyDictionary<Guid, DataStoreItemOwner>>.Succeeded(held);
    }

    // The names of organizations of one tenant, by their Id, in one read made as the tenant.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, string>>> OrganizationNames(
        IReadOnlyCollection<Guid> organizationIds, Guid tenantId, CancellationToken cancellationToken)
    {
        Result<IReadOnlyList<IOrganizationImplementationConfiguration>> read;
        using (new SystemAuthenticationContextScope(_accessor, tenantId))
        {
            read = await _organizations.Get(
                organizationIds, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        }

        return !read.HasSucceeded(out var readValue)
            ? read.PassUp<IReadOnlyDictionary<Guid, string>>()
            : Result<IReadOnlyDictionary<Guid, string>>.Succeeded(readValue!.ToDictionary(organization => organization.Id, organization => organization.Name));
    }

    [ReturnsResultCodes(91763)]
    private IGenericMessage OrganizationMissing(IWorkspaceImplementationConfiguration workspace) =>
        DataStoreItemOwnershipLog<DataStoreItemOwnership>.OwnerOrganizationMissing(_logger, workspace.Name, workspace.OrganizationId.ToString("D", CultureInfo.InvariantCulture));

    // One item asked about, with the tenant of its store and the owners read in that tenant.
    private sealed record ScopedItem(DataStoreItemReference Reference, Guid TenantId, DataStoreItemOwners Owners)
    {
        public DataStoreItemOwner? Owner => Owners.Of(Reference.PathId, Reference.ContainerId);
    }
}
