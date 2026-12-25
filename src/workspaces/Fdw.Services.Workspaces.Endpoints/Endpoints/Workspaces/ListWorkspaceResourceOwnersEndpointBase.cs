using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Answers which workspaces own a resource: every workspace with a current <c>Owns</c> row for it that the caller may view (FDW-9475).</summary>
/// <remarks>
/// The rows are read through <see cref="IWorkspaceResourceOwners"/>, as the caller's tenant, so a workspace of another tenant is never in the answer. Each owner is then read and
/// judged by <see cref="IWorkspaceAccessPolicy.MayView"/>: one the caller may not view is left out and not named, and an undetermined decision is passed on.
/// </remarks>
public abstract class ListWorkspaceResourceOwnersEndpointBase
    : CrudListEndpointBase<WorkspaceResourceOwnersRequest, WorkspaceResourceOwnerDto>
{
    private readonly IWorkspaceResourceOwners _owners;
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IAuthenticationContextAccessor _authContext;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceResourceOwnersEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="owners">Reads the <c>Owns</c> rows of a resource.</param>
    /// <param name="workspaces">Reads the owning workspaces, with their members.</param>
    /// <param name="access">Decides whether the caller may view each owner.</param>
    /// <param name="authContext">The caller, whose tenant the rows are read as.</param>
    protected ListWorkspaceResourceOwnersEndpointBase(
        ILogger<ListWorkspaceResourceOwnersEndpointBase> logger,
        IWorkspaceResourceOwners owners,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IAuthenticationContextAccessor authContext) : base(logger)
    {
        _owners = owners;
        _workspaces = workspaces;
        _access = access;
        _authContext = authContext;
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>Which workspaces own a thing is part of viewing each of them: <see cref="IWorkspaceAccessPolicy.MayView"/> decides, owner by owner.</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/resources/{ResourceType}/{ResourceId}/owners";

    /// <inheritdoc />
    protected override string EndpointSummary => "List the workspaces that own a resource";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns every workspace the caller may view that owns the resource: its id and name, and the id of its Owns row. A workspace the caller may not view is left out.";

    /// <inheritdoc />
    protected override async Task<IGenericResult<List<WorkspaceResourceOwnerDto>>> LoadItems(
        WorkspaceResourceOwnersRequest request, CancellationToken ct)
    {
        WorkspaceResourceRoutesLog.ReadingOwners(Logger, request.ResourceType, request.ResourceId);

        var kind = WorkspaceItemTypes.ByName(request.ResourceType);
        if (ReferenceEquals(kind, WorkspaceItemTypes.NotFound))
        {
            return GenericResult<List<WorkspaceResourceOwnerDto>>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeUnknown"), Logger,
                ResultDetails.Create(
                    "name", request.ResourceId.ToString("D"),
                    "value", request.ResourceType,
                    "kinds", string.Join(", ", WorkspaceItemTypes.All().Select(k => k.Name).OrderBy(n => n, StringComparer.Ordinal))));
        }

        if (_authContext.Current is not { ActiveTenantId: { } tenantId })
            return GenericResult<List<WorkspaceResourceOwnerDto>>.Failure(WorkspaceResourceRoutesLog.OwnersCallerHasNoTenant(Logger, kind.Name, request.ResourceId));

        var owners = await _owners.Owners(kind.Name, request.ResourceId, tenantId, ct).ConfigureAwait(false);
        if (owners.IsFailure) return owners.ToNewResult<List<WorkspaceResourceOwnerDto>>();

        var rows = owners.Value ?? [];
        if (rows.Count == 0)
        {
            WorkspaceResourceRoutesLog.OwnersListed(Logger, kind.Name, request.ResourceId, 0);
            return GenericResult<List<WorkspaceResourceOwnerDto>>.Success([]);
        }

        // One level down: viewing is decided from a workspace's members. Read as the caller, so one it cannot see is absent from the set.
        var workspaces = await _workspaces.Get(
            [.. rows.Select(r => r.WorkspaceId).Distinct()], ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (workspaces.IsFailure) return workspaces.ToNewResult<List<WorkspaceResourceOwnerDto>>();

        var read = (workspaces.Value ?? []).ToDictionary(w => w.Id);
        var answer = new List<WorkspaceResourceOwnerDto>();
        foreach (var row in rows)
        {
            if (!read.TryGetValue(row.WorkspaceId, out var workspace))
            {
                WorkspaceResourceRoutesLog.OwnerLeftOut(Logger, kind.Name, request.ResourceId, row.WorkspaceId);
                continue;
            }

            var permitted = await _access.ItemAccess(workspace, ct).ConfigureAwait(false);
            if (permitted.IsFailure || permitted.Value is not { } access || !access.On(kind.Name).MayView)
            {
                if (permitted.IsFailure && !WorkspaceAccessRefusals.Hides(permitted)) return permitted.ToNewResult<List<WorkspaceResourceOwnerDto>>();
                WorkspaceResourceRoutesLog.OwnerLeftOut(Logger, kind.Name, request.ResourceId, row.WorkspaceId);
                continue;
            }

            answer.Add(new WorkspaceResourceOwnerDto { WorkspaceId = workspace.Id, WorkspaceName = workspace.Name, AttachmentId = row.AttachmentId });
        }

        WorkspaceResourceRoutesLog.OwnersListed(Logger, kind.Name, request.ResourceId, answer.Count);
        return GenericResult<List<WorkspaceResourceOwnerDto>>.Success(answer);
    }
}
