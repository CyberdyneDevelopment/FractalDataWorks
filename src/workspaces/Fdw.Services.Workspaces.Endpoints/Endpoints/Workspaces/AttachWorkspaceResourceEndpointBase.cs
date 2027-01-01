using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Attaches a resource to a workspace — puts one node on its map.</summary>
/// <remarks>
/// Inserted directly through the gateway rather than by loading the workspace aggregate, mutating
/// its composed Resources list and calling the domain provider's Save: that Save cascades every
/// item currently in the list as a fresh INSERT (ImplementationProviderBase.SaveOneChild has no
/// update/diff path), so re-saving an aggregate that already has resources attached would duplicate
/// every one of them. One row in, one INSERT — the same shape SaveSourceMappingsEndpointBase uses
/// for FieldMapping, and for the same reason.
/// </remarks>
public abstract class AttachWorkspaceResourceEndpointBase
    : CrudCreateEndpointBase<AttachWorkspaceResourceRequest, WorkspaceMapNodeDto>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IWorkspaceSubjectLabels _labels;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly Func<IConfigurationPlacement> _placement;
    private readonly Func<IWorkspaceResourceOwners> _owners;
    private readonly Func<IEnumerable<IWorkspaceOwnershipKeeper>> _keepers;

    // Set by CheckExists when it finds a conflict, read back by DuplicateMessage -- both run within
    // the same request via CrudCreateEndpointBase.HandleAsync, in that order, on a per-request
    // endpoint instance, so this is never stale or shared across requests.
    private WorkspaceResourceConfiguration? _conflict;

    /// <summary>Initializes a new instance of the <see cref="AttachWorkspaceResourceEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">Reads and saves the workspaces.</param>
    /// <param name="access">Decides who may change a workspace.</param>
    /// <param name="labels">States the label of each kind of resource, from the package that owns the kind.</param>
    /// <param name="authContext">Gives the caller.</param>
    /// <remarks>
    /// The placement and the owners an attach as owned needs (FDW-9475) are taken from the request's services when it asks for them, so a host built on this
    /// constructor attaches as owned with what it registered; the constructor that takes them states them instead.
    /// </remarks>
    protected AttachWorkspaceResourceEndpointBase(
        ILogger<AttachWorkspaceResourceEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IWorkspaceSubjectLabels labels,
        IAuthenticationContextAccessor authContext) : base(logger)
    {
        _workspaces = workspaces;
        _access = access;
        _labels = labels;
        _authContext = authContext;
        _placement = () => Resolve<IConfigurationPlacement>();
        _owners = () => Resolve<IWorkspaceResourceOwners>();
        _keepers = () => Resolve<IEnumerable<IWorkspaceOwnershipKeeper>>();
    }

    /// <summary>Initializes a new instance of the <see cref="AttachWorkspaceResourceEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">Reads and saves the workspaces.</param>
    /// <param name="access">Decides who may change a workspace.</param>
    /// <param name="labels">States the label of each kind of resource, from the package that owns the kind.</param>
    /// <param name="authContext">Gives the caller.</param>
    /// <param name="placement">Re-owns a thing attached as owned, in the unit that attaches it, so it has one owner (FDW-9475).</param>
    /// <param name="owners">Reads the workspaces that own a thing now, so an attach as owned that moves it asks the caller may change each of them.</param>
    /// <param name="keepers">Say who may give an owner to a thing that has none, for the kinds that must keep one (FDW-11040).</param>
    protected AttachWorkspaceResourceEndpointBase(
        ILogger<AttachWorkspaceResourceEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IWorkspaceSubjectLabels labels,
        IAuthenticationContextAccessor authContext,
        IConfigurationPlacement placement,
        IWorkspaceResourceOwners owners,
        IEnumerable<IWorkspaceOwnershipKeeper> keepers) : base(logger)
    {
        _workspaces = workspaces;
        _access = access;
        _labels = labels;
        _authContext = authContext;
        _placement = () => placement;
        _owners = () => owners;
        _keepers = () => keepers;
    }

    /// <summary>Initializes a new instance of the <see cref="AttachWorkspaceResourceEndpointBase"/> class.</summary>
    /// <remarks>Labels the two kinds 1.8.0 labelled, a data set and a data view, and no other, as the host built on this constructor did; a host that attaches a data store passes the label service instead.</remarks>
    protected AttachWorkspaceResourceEndpointBase(
        ILogger<AttachWorkspaceResourceEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IDataSetConfigurationProvider dataSets,
        IDataSetVariationConfigurationProvider variations,
        IAuthenticationContextAccessor authContext)
        : this(logger, workspaces, access, ReleaseOneEightResourceLabels.Of(dataSets, variations), authContext)
    {
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="IWorkspaceAccessPolicy.MayAddItems"/> decides: the owner, a member whose role adds
    /// items of the type, or a holder of <c>workspaces:write</c> -- so the platform permission is not the gate
    /// in front of it (FDW-936). A data set asks <see cref="IWorkspaceAccessPolicy.MayAttachDataSet"/>
    /// instead, which also needs the caller to see the set and hold a grant for it (FDW-937).
    /// </remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/resources";

    /// <inheritdoc />
    protected override string EndpointSummary => "Attach a resource to a workspace";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Adds one node to the workspace's map. Returns the created attachment.";

    /// <inheritdoc />
    protected override string GetResourceName(AttachWorkspaceResourceRequest request) => request.Name;

    /// <summary>Resolves a human label for the attached resource, from the package that owns its kind.</summary>
    /// <remarks>
    /// The label is the one the owner of the kind states through <see cref="IWorkspaceSubjectLabelSource"/> (FDW-8978), read through <see cref="IWorkspaceSubjectLabels"/>: a data set, a data view, a connection, a
    /// data store, a pipeline and a calculation have one. A registered kind whose owner states none, or whose package the host does not register, refuses with <c>WorkspaceItemTypeNotAttachable</c>, which says so, rather than falling back
    /// to the raw resource id as a label: inventing a name would read as a real label rather than as the gap it is. A resource that is not there, or was retired, refuses with
    /// <c>WorkspaceChildNotFound</c>.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual async Task<Result<string>> ResolveResourceLabel(
        string workspaceName, string resourceType, Guid resourceId, CancellationToken ct)
    {
        var read = await _labels.Of(resourceType, resourceId, ct).ConfigureAwait(false);
        if (read.IsNone)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger,
                ResultDetails.Create("name", resourceType));
        }

        if (!read.HasSucceeded(out var readValue) || readValue is null) return read.PassUp<string>();

        if (ReferenceEquals(readValue.State, WorkspaceSubjectLabelStates.KindStatesNoLabel))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeNotAttachable"), Logger,
                ResultDetails.Create("name", workspaceName, "kind", resourceType));
        }

        return readValue is { Label.Length: > 0 } labelled
            ? Result<string>.Succeeded(labelled.Label)
            : Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceChildNotFound"), Logger,
                ResultDetails.Create("name", resourceType, "kind", "resource", "id", resourceId.ToString()));
    }

    /// <inheritdoc />
    /// <remarks>
    /// UX_WorkspaceResource_Workspace_Type_Resource_Current is unique on (WorkspaceConfigurationRowId,
    /// ResourceType, ResourceId) WHERE IsCurrent = 1 -- the same resource cannot be attached to the
    /// same workspace twice, under any relationship. A prior version of this comment said otherwise;
    /// the schema was always the truth and the comment was wrong, not the constraint.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(AttachWorkspaceResourceRequest request, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (workspace.IsNone) return Result<bool>.Succeeded(false);
        if (!workspace.HasSucceeded(out var workspaceValue) || workspaceValue is null) return workspace.PassUp<bool>();

        // Asked before any conflict is reported: the base answers 409 ahead of Create, and a 409 naming
        // what is already here would confirm a workspace the caller may not see. A refused caller goes
        // on to Create, which refuses them with the policy's own answer (FDW-937).
        var permitted = await _access.MayAddItems(workspaceValue, request.ResourceType, ct).ConfigureAwait(false);
        if (WorkspaceAccessRefusals.IsRefusal(permitted)) return Result<bool>.Succeeded(false);
        if (!permitted.IsSuccess) return permitted.PassUp<bool>();

        // The workspace's resources are composed with it: a resource row hangs from the workspace by RowId.
        _conflict = workspaceValue.Resources.FirstOrDefault(r =>
            string.Equals(r.ResourceType, request.ResourceType, StringComparison.Ordinal)
            && r.ResourceId == request.ResourceId);
        return Result<bool>.Succeeded(_conflict is not null);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The generic base wording ("A workspaces with this name already exists") is CrudCreate's
    /// duplicate-by-name text, and this endpoint's conflict isn't about the workspace's name at
    /// all -- it's a resource already attached under another relationship. _conflict's Name is
    /// already the resolved data set label (stamped when it was first attached), so naming it here
    /// costs nothing extra.
    /// </remarks>
    protected override string DuplicateMessage(AttachWorkspaceResourceRequest request) =>
        _conflict is null
            ? base.DuplicateMessage(request)
            : $"'{_conflict.Name}' is already attached to '{request.Name}' as {_conflict.Relationship}";

    // An attach as owned writes an Owns link, which a kind that states it cannot be owned is refused (FDW-8980), as placement and the owner service refuse it.
    [ReturnsResultCodes(20061)]
    private Result NotOwnable(AttachWorkspaceResourceRequest request, IWorkspaceItemType kind) =>
        !kind.CanBeOwned && ReferenceEquals(WorkspaceResourceRelationships.ByName(request.Relationship), WorkspaceResourceRelationships.ByName("Owns"))
            ? Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeNotOwnable"), Logger,
                ResultDetails.Create("name", request.Name, "kind", request.ResourceType, "kinds", OwnableItemTypes.Names()))
            : Result.Succeeded();

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceMapNodeDto>> Create(
        AttachWorkspaceResourceRequest request, CancellationToken ct)
    {
        var kind = WorkspaceItemTypes.ByName(request.ResourceType);
        if (ReferenceEquals(kind, WorkspaceItemTypes.NotFound))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeUnknown"), Logger,
                ResultDetails.Create(
                    "name", request.Name,
                    "value", request.ResourceType,
                    "kinds", string.Join(", ", WorkspaceItemTypes.All().Select(k => k.Name).OrderBy(n => n, StringComparer.Ordinal))));
        }

        if (ReferenceEquals(WorkspaceResourceRelationships.ByName(request.Relationship), WorkspaceResourceRelationships.NotFound))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLifecycleValueInvalid"), Logger,
                ResultDetails.Create("name", request.Name, "field", "relationship", "value", request.Relationship ?? string.Empty));
        }

        if (kind.Listing.ReadByOwnSource)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeNotLinked"), Logger, ResultDetails.Create("name", request.Name, "kind", kind.Name));
        }

        var notOwnable = NotOwnable(request, kind);
        if (!notOwnable.IsSuccess) return notOwnable.PassUp<WorkspaceMapNodeDto>();

        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (workspace.IsNone) return WorkspaceAccessRefusals.Absent<WorkspaceMapNodeDto>(request.Name, Logger);
        if (!workspace.HasSucceeded(out var workspaceValue) || workspaceValue is null) return workspace.PassUp<WorkspaceMapNodeDto>();

        var permitted = string.Equals(request.ResourceType, "DataSet", StringComparison.Ordinal)
            ? await _access.MayAttachDataSet(workspaceValue, request.ResourceId, ct).ConfigureAwait(false)
            : await _access.MayAddItems(workspaceValue, request.ResourceType, ct).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted.PassUp<WorkspaceMapNodeDto>();

        var held = WorkspaceItemAllowance.Check(workspaceValue, kind, Logger);
        if (!held.IsSuccess) return held.PassUp<WorkspaceMapNodeDto>();

        if (_authContext.Current is not { } caller || !Guid.TryParse(caller.UserId, out var addedByUserId))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the caller could not be resolved"));
        }

        return await Attach(request, workspaceValue, caller, addedByUserId, ct).ConfigureAwait(false);
    }

    // The attach once the request, the workspace and the caller are known: an attach as owned is judged as a move first (FDW-9475), then the thing is labelled and
    // its row written. Labelled after the move is judged, so a caller who may not take the thing learns nothing of it from the label read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WorkspaceMapNodeDto>> Attach(
        AttachWorkspaceResourceRequest request, IWorkspaceImplementationConfiguration workspace, IAuthenticationContext caller, Guid addedByUserId, CancellationToken ct)
    {
        var owned = ReferenceEquals(WorkspaceResourceRelationships.ByName(request.Relationship), WorkspaceResourceRelationships.ByName("Owns"));
        var moved = owned
            ? await OwnersLeft(request, workspace, caller, ct).ConfigureAwait(false)
            : Result<IReadOnlyList<Guid>>.Succeeded([]);
        if (!moved.HasSucceeded(out var movedValue)) return moved.PassUp<WorkspaceMapNodeDto>();
        if (movedValue is { Count: > 0 } from)
        {
            WorkspaceResourceRoutesLog<CrudCreateEndpointBase<AttachWorkspaceResourceRequest, WorkspaceMapNodeDto>>.OwnershipMoving(
                Logger, request.ResourceType, request.ResourceId, string.Join(", ", from.Select(id => id.ToString("D"))), workspace.Id, addedByUserId);
        }

        var label = await ResolveResourceLabel(request.Name, request.ResourceType, request.ResourceId, ct).ConfigureAwait(false);
        if (!label.HasSucceeded(out var labelValue)) return label.PassUp<WorkspaceMapNodeDto>();

        var resource = new WorkspaceResourceConfiguration
        {
            Id = Guid.CreateVersion7(),
            // The column is NOT NULL but carries no identity of its own beyond the resource it
            // names — the attachment IS the row, so its Name is the resource's own label.
            Name = labelValue!,
            ResourceType = request.ResourceType,
            ResourceId = request.ResourceId,
            Relationship = request.Relationship,
            AddedByUserId = addedByUserId,
            // Why stamped here: MsSqlInsertTranslator writes every mapped column explicitly, so the
            // unset CLR default (0001-01-01) would overwrite DEFAULT (sysdatetimeoffset()) rather
            // than deferring to it. (FDW-793)
            CreateDate = DateTimeOffset.UtcNow,
        };

        var saved = await Save(workspace, resource, owned, ct).ConfigureAwait(false);
        return saved.IsSuccess ? Result<WorkspaceMapNodeDto>.Succeeded(Node(resource)) : saved.PassUp<WorkspaceMapNodeDto>();
    }

    // The resource is a child of the workspace aggregate: saving the workspace writes it under the workspace's current row, and the version it replaces keeps the
    // children it had. A thing attached as owned has one owner: in the same unit, its owning links in other workspaces (the default placement's, a stated one) are
    // retired, never left beside this one (FDW-9475, scn4).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> Save(IWorkspaceImplementationConfiguration workspace, WorkspaceResourceConfiguration resource, bool owned, CancellationToken ct)
    {
        workspace.Resources.Add(resource);
        return owned
            ? _workspaces.UpdateAlongside(
                workspace, workspace.Domain, workspace.Implementation, workspace.Name,
                (unit, token) => _placement().Reown(new PlacementRequest(resource.ResourceType, resource.ResourceId, resource.Name), workspace.Id, unit, token),
                ct)
            : _workspaces.Update(workspace, workspace.Domain, workspace.Implementation, workspace.Name, ct);
    }

    // The map node an attach answers: the row it wrote, unplaced.
    private static WorkspaceMapNodeDto Node(WorkspaceResourceConfiguration resource) => new()
    {
        Id = resource.Id.ToString(),
        Label = resource.Name,
        NodeType = resource.ResourceType,
        Category = resource.Relationship,
        X = null,
        Y = null,
        Metadata = new System.Collections.Generic.Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["resourceId"] = resource.ResourceId.ToString(),
            ["addedByUserId"] = resource.AddedByUserId.ToString(),
        },
    };

    // FDW-9475: an attach as owned of a thing another workspace owns MOVES it, so the caller must be able to change every workspace that owns it now, as well as
    // the one it attaches to. Read and judged before the unit opens, as the caller: an owner the caller cannot see, or may not change, refuses the attach with a
    // coded 403 and nothing is written. Answers the workspaces it moves from, none when this workspace is the only owner or nobody owns it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<Guid>>> OwnersLeft(
        AttachWorkspaceResourceRequest request, IWorkspaceImplementationConfiguration workspace, IAuthenticationContext caller, CancellationToken ct)
    {
        if (caller.ActiveTenantId is not { } tenantId)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the caller has no active tenant"));
        }

        var owners = await _owners().Owners(request.ResourceType, request.ResourceId, tenantId, ct).ConfigureAwait(false);
        if (!owners.HasSucceeded(out var ownersValue) || ownersValue is null) return owners.PassUp<IReadOnlyList<Guid>>();

        List<Guid> others = [.. ownersValue.Select(owner => owner.WorkspaceId).Where(id => id != workspace.Id).Distinct()];
        WorkspaceResourceRoutesLog<CrudCreateEndpointBase<AttachWorkspaceResourceRequest, WorkspaceMapNodeDto>>.CheckingCurrentOwners(Logger, request.ResourceType, request.ResourceId, others.Count);
        if (ownersValue.Count == 0)
        {
            var adopted = await AdoptionAdmitted(request, ct).ConfigureAwait(false);
            if (!adopted.IsSuccess) return adopted.PassUp<IReadOnlyList<Guid>>();
        }

        if (others.Count == 0) return Result<IReadOnlyList<Guid>>.Succeeded(others);

        var read = await _workspaces.Get(others, ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (read.IsNone)
        {
            // Nothing is visible, so the first of the owners is the hidden one, as the loop below would report it.
            WorkspaceResourceRoutesLog<CrudCreateEndpointBase<AttachWorkspaceResourceRequest, WorkspaceMapNodeDto>>.CurrentOwnerHidden(Logger, request.ResourceType, request.ResourceId, others[0]);
            return MoveRefused(request);
        }

        if (!read.HasSucceeded(out var readValue) || readValue is null) return read.PassUp<IReadOnlyList<Guid>>();

        var visible = readValue.ToDictionary(owner => owner.Id);
        foreach (var other in others)
        {
            // An owner the caller cannot see is one it may not change; which one it is, is not said to the caller.
            if (!visible.TryGetValue(other, out var current))
            {
                WorkspaceResourceRoutesLog<CrudCreateEndpointBase<AttachWorkspaceResourceRequest, WorkspaceMapNodeDto>>.CurrentOwnerHidden(Logger, request.ResourceType, request.ResourceId, other);
                return MoveRefused(request);
            }

            var permitted = await _access.MayManageItems(current, request.ResourceType, ct).ConfigureAwait(false);
            if (!permitted.IsSuccess && !WorkspaceAccessRefusals.IsRefusal(permitted)) return permitted.PassUp<IReadOnlyList<Guid>>();
            if (permitted.IsFailure)
            {
                // Ended here (FDW-10710): the caller is told the move is refused, and not which owner refused it.
                permitted.LogAndEnd(reason => WorkspaceResourceRoutesLog<CrudCreateEndpointBase<AttachWorkspaceResourceRequest, WorkspaceMapNodeDto>>.CurrentOwnerNotWritable(
                    Logger, request.ResourceType, request.ResourceId, other, reason.Message));
                return MoveRefused(request);
            }
        }

        return Result<IReadOnlyList<Guid>>.Succeeded(others);
    }

    // A kind that must keep an owner says who may give one to a thing that has none (FDW-11040).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> AdoptionAdmitted(AttachWorkspaceResourceRequest request, CancellationToken ct)
    {
        foreach (var keeper in _keepers())
        {
            var adopted = await keeper.AdmitsAdoption(request.ResourceType, request.ResourceId, ct).ConfigureAwait(false);
            if (!adopted.IsSuccess) return adopted;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(100010)]
    private Result<IReadOnlyList<Guid>> MoveRefused(AttachWorkspaceResourceRequest request) =>
        Failure.From(
            WorkspacesResultCodes.ByName("WorkspaceOwnershipMoveNotPermitted"), Logger,
            ResultDetails.Create("name", request.Name, "kind", request.ResourceType, "resourceId", request.ResourceId.ToString("D")));
}
