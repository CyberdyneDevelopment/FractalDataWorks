using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Modifies a workspace.</summary>
/// <remarks>
/// A null field on the request means "leave it alone", which is what PATCH means. The existing
/// configuration is re-read and only the supplied fields are moved, so an omitted Status is never
/// mistaken for a request to blank it.
/// </remarks>
public abstract class UpdateWorkspaceEndpointBase : CrudUpdateEndpointBase<UpdateWorkspaceRequest, WorkspaceDetailResponse>
{
    private readonly IWorkspaceConfigurationProvider _provider;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="UpdateWorkspaceEndpointBase"/> class.</summary>
    protected UpdateWorkspaceEndpointBase(
        ILogger<UpdateWorkspaceEndpointBase> logger,
        IWorkspaceConfigurationProvider provider,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _provider = provider;
        _access = access;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="IWorkspaceAccessPolicy.MayWrite"/> decides: the owner, a member whose role may
    /// change it, or a holder of <c>workspaces:write</c> -- so the platform permission is not the gate
    /// in front of it (FDW-936).
    /// </remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string GetResourceIdentifier(UpdateWorkspaceRequest request) => request.Name;

    /// <inheritdoc />
    protected override async Task<IGenericResult<WorkspaceDetailResponse?>> FindForUpdate(
        UpdateWorkspaceRequest request, CancellationToken ct)
    {
        var result = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (result.IsFailure) return result.ToNewResult<WorkspaceDetailResponse?>();
        if (result.Value is null) return GenericResult<WorkspaceDetailResponse?>.Success(null);

        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), result.Value, Logger, ct).ConfigureAwait(false);
        if (ownership.IsFailure) return ownership.ToNewResult<WorkspaceDetailResponse?>();

        // Only what tells the caller the workspace is there; the update answers with the detail the caller may see.
        return GenericResult<WorkspaceDetailResponse?>.Success(WorkspaceResponseMapper.ToDetail(result.Value, ownership.Value!, WorkspaceItemAccess.None));
    }

    /// <summary>
    /// Rejects a supplied Status, Visibility or JoinPolicy that is not a registered option.
    /// </summary>
    /// <remarks>
    /// Only what was supplied is checked. A null field means "leave it alone", so validating it
    /// would reject every PATCH that does not restate all four.
    /// </remarks>
    /// <param name="request">The update request.</param>
    protected virtual IGenericResult ValidateLifecycle(UpdateWorkspaceRequest request)
    {
        var status = WorkspaceLifecycleValidator.ValidateStatus(request.Name, request.Status, Logger);
        if (status.IsFailure) return status;

        var visibility = WorkspaceLifecycleValidator.ValidateVisibility(request.Name, request.Visibility, Logger);
        return visibility.IsFailure
            ? visibility
            : WorkspaceLifecycleValidator.ValidateJoinPolicy(request.Name, request.JoinPolicy, Logger);
    }

    /// <inheritdoc />
    protected override async Task<IGenericResult<WorkspaceDetailResponse>> Update(
        UpdateWorkspaceRequest request, WorkspaceDetailResponse existing, CancellationToken ct)
    {
        var lifecycle = ValidateLifecycle(request);
        if (lifecycle.IsFailure) return lifecycle.ToNewResult<WorkspaceDetailResponse>();

        var current = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (current.IsFailure) return current.ToNewResult<WorkspaceDetailResponse>();

        if (current.Value is null)
        {
            return GenericResult<WorkspaceDetailResponse>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger,
                ResultDetails.Create("name", request.Name));
        }

        var config = current.Value;

        // After the load, because the decision is about THIS workspace: who owns it and who is in
        // it are on the row. workspaces:write got the caller this far and says nothing about which
        // workspace they may change.
        var permitted = await _access.MayWrite(config, ct).ConfigureAwait(false);
        if (permitted.IsFailure) return permitted.ToNewResult<WorkspaceDetailResponse>();

        var classification = DataClassificationValidator.Validate(request.ClassificationId, Logger);
        if (classification.IsFailure) return classification.ToNewResult<WorkspaceDetailResponse>();

        var inTenant = await CheckOrganization(request, config, ct).ConfigureAwait(false);
        if (inTenant.IsFailure) return inTenant.ToNewResult<WorkspaceDetailResponse>();

        ApplyFields(config, request);

        var joining = ApplyJoining(request, config);
        if (!joining.IsSuccess) return joining.ToNewResult<WorkspaceDetailResponse>();

        var changed = await SaveThroughGate(config, joining.Value, ct).ConfigureAwait(false);
        if (!changed.IsSuccess || changed.Value is null) return changed.ToNewResult<WorkspaceDetailResponse>();

        return await Detail(config, changed.Value, ct).ConfigureAwait(false);
    }

    private async Task<IGenericResult<WorkspaceDetailResponse>> Detail(
        IWorkspaceImplementationConfiguration config, IReadOnlyList<WorkspaceResourceConfiguration> released, CancellationToken ct)
    {
        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), config, Logger, ct).ConfigureAwait(false);
        if (ownership.IsFailure) return ownership.ToNewResult<WorkspaceDetailResponse>();

        // Someone who may change the workspace by a permission alone may not be shown what it holds: the answer then lists none of it.
        var access = await _access.ItemAccess(config, ct).ConfigureAwait(false);
        if (WorkspaceAccessRefusals.IsUndetermined(access)) return access.ToNewResult<WorkspaceDetailResponse>();

        var detail = WorkspaceResponseMapper.ToDetail(config, ownership.Value!, access.IsSuccess && access.Value is { } shown ? shown : WorkspaceItemAccess.None);
        detail.Released = [.. released.Select(resource => new WorkspaceResourceDto
        {
            Id = resource.Id,
            ResourceType = resource.ResourceType,
            ResourceId = resource.ResourceId,
            Relationship = resource.Relationship,
        })];
        var named = await WorkspacePeople.Fill(
            detail, Resolve<IUserConfigurationProvider>(), Resolve<IRoleConfigurationProvider>(), Resolve<IConfigurationGatewayProvider>(), ct).ConfigureAwait(false);
        return named.IsFailure ? named.ToNewResult<WorkspaceDetailResponse>() : GenericResult<WorkspaceDetailResponse>.Success(detail);
    }

    // Applies the join policy, the role it gives and the stand-in seed; answers the standing the change opens, or null when it opens none.
    [ApprovedFallback("an update that omits a field keeps the stored value")]
    private IGenericResult<WorkspaceStandingGrant?> ApplyJoining(UpdateWorkspaceRequest request, IWorkspaceImplementationConfiguration config)
    {
        // The role travels with the policy it is stored under: kept while the policy still auto-approves,
        // cleared when it no longer does, and validated against the policy the row will have (FDW-1070).
        var joinPolicy = request.JoinPolicy ?? config.JoinPolicy;
        var autoApproveRole = request.AutoApproveRole
            ?? (WorkspaceJoinPolicies.ByName(joinPolicy).AutoApproves ? config.AutoApproveRole : null);
        var autoApprove = WorkspaceLifecycleValidator.ValidateAutoApproveRole(config, joinPolicy, autoApproveRole, Logger);
        if (autoApprove.IsFailure) return autoApprove.ToNewResult<WorkspaceStandingGrant?>();

        var opened = OpensAutoApproval(config, joinPolicy, autoApproveRole);
        config.JoinPolicy = joinPolicy;
        config.AutoApproveRole = autoApproveRole;
        config.StandInSeed = request.StandInSeed ?? config.StandInSeed;
        return GenericResult<WorkspaceStandingGrant?>.Success(opened);
    }

    // Saves the change through the owned item gate (FDW-8121) and answers what a closed workspace gave back. A save that leaves the workspace closed
    // releases what it owns of the lent kinds, which passes the gate before anything is saved: a caller who may not release one of them closes
    // nothing. Opening joining without an approval gives standing to whoever joins, so it passes the gate as well.
    private async Task<IGenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>> SaveThroughGate(
        IWorkspaceImplementationConfiguration config, WorkspaceStandingGrant? opened, CancellationToken ct)
    {
        IReadOnlyList<WorkspaceResourceConfiguration> closing = WorkspaceStatuses.ByName(config.Status).IsClosed ? [.. config.Resources] : [];
        IReadOnlyList<WorkspaceResourceConfiguration> gaveBack = [];
        var gate = Resolve<IWorkspaceOwnedItemGate>();
        Task<IGenericResult> Change(CancellationToken cancellationToken) => gate.Release(config, closing, async token =>
        {
            var made = await SaveAndGiveBack(config, token).ConfigureAwait(false);
            if (made.IsSuccess && made.Value is not null) gaveBack = made.Value;
            return made;
        }, cancellationToken);

        var changed = opened is null
            ? await Change(ct).ConfigureAwait(false)
            : await gate.Admit(config, opened, Change, ct).ConfigureAwait(false);
        return changed.IsFailure
            ? changed.ToNewResult<IReadOnlyList<WorkspaceResourceConfiguration>>()
            : GenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>.Success(gaveBack);
    }

    // The standing the change opens: joining without an approval where the workspace did not allow it, or for another role; null when it opens none.
    private static WorkspaceStandingGrant? OpensAutoApproval(IWorkspaceImplementationConfiguration stored, string joinPolicy, string? autoApproveRole)
    {
        if (autoApproveRole is null || !WorkspaceJoinPolicies.ByName(joinPolicy).AutoApproves) return null;

        return WorkspaceJoinPolicies.ByName(stored.JoinPolicy).AutoApproves && string.Equals(stored.AutoApproveRole, autoApproveRole, StringComparison.Ordinal)
            ? null
            : WorkspaceStandingGrant.AutoApprovalOpened(autoApproveRole);
    }

    // Saves the fields, and for a workspace the save leaves closed releases what it gives back in the same write; answers the rows given back.
    private async Task<IGenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>> SaveAndGiveBack(
        IWorkspaceImplementationConfiguration config, CancellationToken ct)
    {
        // This is a plain field-only PATCH -- Members/Resources/Relationships are never touched
        // here (they have their own dedicated attach/detach/add/remove/create/update endpoints,
        // which write directly through the gateway). _provider.Save's cascade would otherwise
        // walk whatever Get() composed onto these collections and re-INSERT every one of them on
        // every unrelated field change (FDW-801) -- an unnecessary re-version of unrelated rows
        // at best, a lost-update race against a concurrent child edit at worst. Cleared for the
        // save and restored immediately after, so the response DTO still reflects them.
        var members = config.Members;
        var resources = config.Resources;
        var relationships = config.Relationships;
        config.Members = [];
        config.Resources = [];
        config.Relationships = [];
        var (itemTypes, roles, roleRights) = (config.ItemTypes, config.Roles, config.RoleRights);
        (config.ItemTypes, config.Roles, config.RoleRights) = ([], [], []);

        var saved = WorkspaceStatuses.ByName(config.Status).IsClosed
            ? await CloseInOneWrite(config, resources, ct).ConfigureAwait(false)
            : await SaveFields(config, ct).ConfigureAwait(false);

        config.Members = members;
        config.Resources = resources;
        config.Relationships = relationships;
        (config.ItemTypes, config.Roles, config.RoleRights) = (itemTypes, roles, roleRights);

        if (!saved.IsSuccess || saved.Value is null) return saved;

        foreach (var resource in saved.Value)
            config.Resources.Remove(resource);

        return saved;
    }

    // A save of the fields alone: it releases nothing.
    private async Task<IGenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>> SaveFields(
        IWorkspaceImplementationConfiguration config, CancellationToken ct)
    {
        var saved = await _provider.Update(config, "Workspace", config.Implementation, config.Name, ct).ConfigureAwait(false);
        return saved.IsFailure
            ? saved.ToNewResult<IReadOnlyList<WorkspaceResourceConfiguration>>()
            : GenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>.Success([]);
    }

    // A closed workspace cannot be the scope writes are decided at, so a save that leaves it closed, not only the one that closes it, gives back what
    // it owns of a kind released on archive (FDW-6967). The status and the releases are one unit of work (FDW-8121): a close that fails leaves the
    // workspace as it was, owning what it owned. Answers the rows released.
    private async Task<IGenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>> CloseInOneWrite(
        IWorkspaceImplementationConfiguration config, IList<WorkspaceResourceConfiguration> held, CancellationToken ct)
    {
        var owners = Resolve<IWorkspaceResourceOwners>();
        IReadOnlyList<WorkspaceResourceConfiguration> released = [];
        var closed = await _provider.UpdateAlongside(config, "Workspace", config.Implementation, config.Name, async (unit, token) =>
        {
            // The workspace is written by now, without its children; what the close releases is read from the resources it holds.
            config.Resources = held;
            var given = await owners.ReleaseOnArchive(config, unit, token).ConfigureAwait(false);
            if (given.IsSuccess && given.Value is not null) released = given.Value;
            return given;
        }, ct).ConfigureAwait(false);
        return closed.IsFailure
            ? closed.ToNewResult<IReadOnlyList<WorkspaceResourceConfiguration>>()
            : GenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>.Success(released);
    }

    // The organization a workspace is moved to must be one of its own tenant; leaving it out, or naming the one it is in, asks nothing (FDW-2338).
    private async Task<IGenericResult> CheckOrganization(
        UpdateWorkspaceRequest request, IWorkspaceImplementationConfiguration config, CancellationToken ct)
    {
        if (request.OrganizationId is not { } organizationId || organizationId == config.OrganizationId)
            return GenericResult.Success();

        return await WorkspaceOrganizationCheck.Check(
            Resolve<IOrganizationConfigurationProvider>(), request.Name, organizationId, config.TenantId, Logger, ct).ConfigureAwait(false);
    }

    // The plain fields this PATCH carries. Left out means unchanged, as for every field this update carries.
    // The join policy, its auto-approve role and the stand-in seed stay in Update: the first two are validated
    // together against the policy the row will have, and a refusal there must leave the row as it was read.
    private static void ApplyFields(IWorkspaceImplementationConfiguration config, UpdateWorkspaceRequest request)
    {
        config.DisplayName = request.DisplayName ?? config.DisplayName;
        config.Description = request.Description ?? config.Description;

        if (request.ClassificationId is { } classificationId)
        {
            config.ClassificationId = classificationId;
        }

        config.Purpose = request.Purpose ?? config.Purpose;
        config.HoldsDevelopmentWork = request.HoldsDevelopmentWork ?? config.HoldsDevelopmentWork;
        config.AcceptsPromotions = request.AcceptsPromotions ?? config.AcceptsPromotions;
        config.OrganizationId = request.OrganizationId ?? config.OrganizationId;
        config.Status = request.Status ?? config.Status;
        config.Visibility = request.Visibility ?? config.Visibility;
    }
}
