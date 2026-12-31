using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Results;
using Fdw.MessageLogging;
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceDetailResponse?>> FindForUpdate(
        UpdateWorkspaceRequest request, CancellationToken ct)
    {
        var result = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (result.IsNone) return Result<WorkspaceDetailResponse?>.NoValue();
        if (!result.HasSucceeded(out var resultValue) || resultValue is null) return result.PassUp<WorkspaceDetailResponse?>();

        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), resultValue, Logger, ct).ConfigureAwait(false);
        if (!ownership.HasSucceeded(out var ownershipValue)) return ownership.PassUp<WorkspaceDetailResponse?>();

        // Only what tells the caller the workspace is there; the update answers with the detail the caller may see.
        return Result<WorkspaceDetailResponse?>.Succeeded(WorkspaceResponseMapper.ToDetail(resultValue, ownershipValue!, WorkspaceItemAccess.None));
    }

    /// <summary>
    /// Rejects a supplied Status, Visibility or JoinPolicy that is not a registered option.
    /// </summary>
    /// <remarks>
    /// Only what was supplied is checked. A null field means "leave it alone", so validating it
    /// would reject every PATCH that does not restate all four.
    /// </remarks>
    /// <param name="request">The update request.</param>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result ValidateLifecycle(UpdateWorkspaceRequest request)
    {
        var status = WorkspaceLifecycleValidator.ValidateStatus(request.Name, request.Status, Logger);
        if (!status.IsSuccess) return status;

        var visibility = WorkspaceLifecycleValidator.ValidateVisibility(request.Name, request.Visibility, Logger);
        return visibility.IsSuccess
            ? WorkspaceLifecycleValidator.ValidateJoinPolicy(request.Name, request.JoinPolicy, Logger)
            : visibility;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceDetailResponse>> Update(
        UpdateWorkspaceRequest request, WorkspaceDetailResponse existing, CancellationToken ct)
    {
        var lifecycle = ValidateLifecycle(request);
        if (!lifecycle.IsSuccess) return lifecycle.PassUp<WorkspaceDetailResponse>();

        var current = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (current.IsNone)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger,
                ResultDetails.Create("name", request.Name));
        }

        if (!current.HasSucceeded(out var currentValue) || currentValue is null) return current.PassUp<WorkspaceDetailResponse>();

        var config = currentValue;

        // After the load, because the decision is about THIS workspace: who owns it and who is in
        // it are on the row. workspaces:write got the caller this far and says nothing about which
        // workspace they may change.
        var permitted = await _access.MayWrite(config, ct).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted.PassUp<WorkspaceDetailResponse>();

        var classification = DataClassificationValidator.Validate(request.ClassificationId, Logger);
        if (!classification.IsSuccess) return classification.PassUp<WorkspaceDetailResponse>();

        var inTenant = await CheckOrganization(request, config, ct).ConfigureAwait(false);
        if (!inTenant.IsSuccess) return inTenant.PassUp<WorkspaceDetailResponse>();

        ApplyFields(config, request);

        // No standing opened is a None, which is the normal answer that the save goes ahead without a grant (joiningValue is null); a failure or cancel passes up.
        var joining = ApplyJoining(request, config);
        if (!joining.HasSucceeded(out var joiningValue) && !joining.IsNone) return joining.PassUp<WorkspaceDetailResponse>();

        var changed = await SaveThroughGate(config, joiningValue, ct).ConfigureAwait(false);
        if (changed.IsNone) return Result<WorkspaceDetailResponse>.NoValue();
        return !changed.HasSucceeded(out var changedValue) || changedValue is null
            ? changed.PassUp<WorkspaceDetailResponse>()
            : await Detail(config, changedValue, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WorkspaceDetailResponse>> Detail(
        IWorkspaceImplementationConfiguration config, IReadOnlyList<WorkspaceResourceConfiguration> released, CancellationToken ct)
    {
        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), config, Logger, ct).ConfigureAwait(false);
        if (!ownership.HasSucceeded(out var ownershipValue)) return ownership.PassUp<WorkspaceDetailResponse>();

        // Someone who may change the workspace by a permission alone may not be shown what it holds: the answer then lists none of it.
        var access = await _access.ItemAccess(config, ct).ConfigureAwait(false);
        if (access.IsCancelled) return access.PassUp<WorkspaceDetailResponse>();
        if (!access.IsSuccess && !WorkspaceAccessRefusals.IsRefusal(access)) return access.PassUp<WorkspaceDetailResponse>();

        WorkspaceItemAccess shown;
        if (access.HasSucceeded(out var accessValue) && accessValue is { } rights)
        {
            shown = rights;
        }
        else
        {
            // Ended here: the update is stored, and the answer lists none of the items.
            access.PassUp().LogAndEnd(reason => WorkspacesAnswerLog<UpdateWorkspaceEndpointBase>.UpdatedWorkspaceItemsNotShown(Logger.ForOwner<UpdateWorkspaceEndpointBase>(), config.Name, reason.Message));
            shown = WorkspaceItemAccess.None;
        }

        var detail = WorkspaceResponseMapper.ToDetail(config, ownershipValue!, shown);
        detail.Released = [.. released.Select(resource => new WorkspaceResourceDto
        {
            Id = resource.Id,
            ResourceType = resource.ResourceType,
            ResourceId = resource.ResourceId,
            Relationship = resource.Relationship,
        })];
        var named = await WorkspacePeople.Fill(
            detail, Resolve<IUserConfigurationProvider>(), Resolve<IRoleConfigurationProvider>(), Resolve<IConfigurationGatewayProvider>(), ct).ConfigureAwait(false);
        return !named.IsSuccess ? named.PassUp<WorkspaceDetailResponse>() : Result<WorkspaceDetailResponse>.Succeeded(detail);
    }

    // Applies the join policy, the role it gives and the stand-in seed; answers the standing the change opens, or null when it opens none.
    [ApprovedFallback("an update that omits a field keeps the stored value")]
    [ReturnsResultCodes(20010, 91010)]
    private Result<WorkspaceStandingGrant?> ApplyJoining(UpdateWorkspaceRequest request, IWorkspaceImplementationConfiguration config)
    {
        // The role travels with the policy it is stored under: kept while the policy still auto-approves,
        // cleared when it no longer does, and validated against the policy the row will have (FDW-1070).
        var joinPolicy = request.JoinPolicy ?? config.JoinPolicy;
        var autoApproveRole = request.AutoApproveRole
            ?? (WorkspaceJoinPolicies.ByName(joinPolicy).AutoApproves ? config.AutoApproveRole : null);
        var autoApprove = WorkspaceLifecycleValidator.ValidateAutoApproveRole(config, joinPolicy, autoApproveRole, Logger);
        if (!autoApprove.IsSuccess) return autoApprove.PassUp<WorkspaceStandingGrant?>();

        var opened = OpensAutoApproval(config, joinPolicy, autoApproveRole);
        config.JoinPolicy = joinPolicy;
        config.AutoApproveRole = autoApproveRole;
        config.StandInSeed = request.StandInSeed ?? config.StandInSeed;
        return opened is { } granted
            ? Result<WorkspaceStandingGrant?>.Succeeded(granted)
            : Result<WorkspaceStandingGrant?>.NoValue();
    }

    // Saves the change through the owned item gate (FDW-8121) and answers what a closed workspace gave back. A save that leaves the workspace closed
    // releases what it owns of the lent kinds, which passes the gate before anything is saved: a caller who may not release one of them closes
    // nothing. Opening joining without an approval gives standing to whoever joins, so it passes the gate as well.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<WorkspaceResourceConfiguration>>> SaveThroughGate(
        IWorkspaceImplementationConfiguration config, WorkspaceStandingGrant? opened, CancellationToken ct)
    {
        IReadOnlyList<WorkspaceResourceConfiguration> closing = WorkspaceStatuses.ByName(config.Status).IsClosed ? [.. config.Resources] : [];
        IReadOnlyList<WorkspaceResourceConfiguration> gaveBack = [];
        var gate = Resolve<IWorkspaceOwnedItemGate>();
        Task<Result> Change(CancellationToken cancellationToken) => gate.Release(config, closing, async token =>
        {
            var made = await SaveAndGiveBack(config, token).ConfigureAwait(false);
            if (made.HasSucceeded(out var madeValue) && madeValue is not null) gaveBack = madeValue;
            return made.WithoutValue();
        }, cancellationToken);

        var changed = opened is null
            ? await Change(ct).ConfigureAwait(false)
            : await gate.Admit(config, opened, Change, ct).ConfigureAwait(false);
        return changed.IsSuccess
            ? Result<IReadOnlyList<WorkspaceResourceConfiguration>>.Succeeded(gaveBack)
            : changed.PassUp<IReadOnlyList<WorkspaceResourceConfiguration>>();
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<WorkspaceResourceConfiguration>>> SaveAndGiveBack(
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

        if (!saved.HasSucceeded(out var savedValue) || savedValue is null) return saved;

        foreach (var resource in savedValue)
            config.Resources.Remove(resource);

        return saved;
    }

    // A save of the fields alone: it releases nothing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<WorkspaceResourceConfiguration>>> SaveFields(
        IWorkspaceImplementationConfiguration config, CancellationToken ct)
    {
        var saved = await _provider.Update(config, "Workspace", config.Implementation, config.Name, ct).ConfigureAwait(false);
        return saved.IsSuccess
            ? Result<IReadOnlyList<WorkspaceResourceConfiguration>>.Succeeded([])
            : saved.PassUp<IReadOnlyList<WorkspaceResourceConfiguration>>();
    }

    // A closed workspace cannot be the scope writes are decided at, so a save that leaves it closed, not only the one that closes it, gives back what
    // it owns of a kind released on archive (FDW-6967). The status and the releases are one unit of work (FDW-8121): a close that fails leaves the
    // workspace as it was, owning what it owned. Answers the rows released.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<WorkspaceResourceConfiguration>>> CloseInOneWrite(
        IWorkspaceImplementationConfiguration config, IList<WorkspaceResourceConfiguration> held, CancellationToken ct)
    {
        var owners = Resolve<IWorkspaceResourceOwners>();
        IReadOnlyList<WorkspaceResourceConfiguration> released = [];
        var closed = await _provider.UpdateAlongside(config, "Workspace", config.Implementation, config.Name, async (unit, token) =>
        {
            // The workspace is written by now, without its children; what the close releases is read from the resources it holds.
            config.Resources = held;
            var given = await owners.ReleaseOnArchive(config, unit, token).ConfigureAwait(false);
            if (given.HasSucceeded(out var givenValue) && givenValue is not null) released = givenValue;
            return given.WithoutValue();
        }, ct).ConfigureAwait(false);
        return closed.IsSuccess
            ? Result<IReadOnlyList<WorkspaceResourceConfiguration>>.Succeeded(released)
            : closed.PassUp<IReadOnlyList<WorkspaceResourceConfiguration>>();
    }

    // The organization a workspace is moved to must be one of its own tenant; leaving it out, or naming the one it is in, asks nothing (FDW-2338).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CheckOrganization(
        UpdateWorkspaceRequest request, IWorkspaceImplementationConfiguration config, CancellationToken ct)
    {
        if (request.OrganizationId is not { } organizationId || organizationId == config.OrganizationId)
            return Result.Succeeded();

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
