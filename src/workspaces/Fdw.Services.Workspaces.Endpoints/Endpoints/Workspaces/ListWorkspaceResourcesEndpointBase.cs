using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists what a workspace holds: each resource attached to it, with how it holds it (FDW-9475).</summary>
/// <remarks>
/// Reads the aggregate's composed Resources, as <see cref="ListWorkspaceMembersEndpointBase"/> reads its Members. Two filters narrow the rows, each checked against its
/// collection (<see cref="WorkspaceResourceRelationships"/>, <see cref="WorkspaceItemTypes"/>): a value neither knows is refused, never read as "no filter". The page is cut
/// by the list base from the configured paging, like the other workspace lists.
/// </remarks>
public abstract class ListWorkspaceResourcesEndpointBase
    : CrudListEndpointBase<ListWorkspaceResourcesRequest, WorkspaceHeldResourceDto>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceResourcesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">Reads the workspace, composed with its resources.</param>
    /// <param name="access">Decides whether the caller may view the workspace.</param>
    protected ListWorkspaceResourcesEndpointBase(
        ILogger<ListWorkspaceResourcesEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _workspaces = workspaces;
        _access = access;
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>What a workspace holds is part of viewing it: <see cref="IWorkspaceAccessPolicy.MayView"/> decides.</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/resources";

    /// <inheritdoc />
    protected override string EndpointSummary => "List what a workspace holds";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns the resources attached to the workspace: kind, id, label, relationship, and when and by whom each was attached. Narrow by relationship and by kind.";

    /// <inheritdoc />
    protected override async Task<IGenericResult<List<WorkspaceHeldResourceDto>>> LoadItems(
        ListWorkspaceResourcesRequest request, CancellationToken ct)
    {
        WorkspaceResourceRoutesLog.ListingResources(Logger, request.Name, request.Relationship ?? string.Empty, request.ResourceType ?? string.Empty);

        var filters = Filters(request);
        if (filters.IsFailure) return filters.ToNewResult<List<WorkspaceHeldResourceDto>>();

        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (workspace.IsFailure) return workspace.ToNewResult<List<WorkspaceHeldResourceDto>>();
        if (workspace.Value is null) return Hidden(request.Name);

        var permitted = await _access.ItemAccess(workspace.Value, ct).ConfigureAwait(false);
        if (permitted.IsFailure || permitted.Value is not { } access)
        {
            // A hidden workspace answers as an absent one does here, holding nothing, so its name cannot be confirmed by probing; an undetermined decision is passed on.
            return WorkspaceAccessRefusals.Hides(permitted)
                ? Hidden(request.Name)
                : permitted.ToNewResult<List<WorkspaceHeldResourceDto>>();
        }

        var rows = workspace.Value.Resources
            .Where(r => access.On(r.ResourceType).MayView)
            .Where(r => filters.Value.Relationship is null || string.Equals(r.Relationship, filters.Value.Relationship, StringComparison.OrdinalIgnoreCase))
            .Where(r => filters.Value.ResourceType is null || string.Equals(r.ResourceType, filters.Value.ResourceType, StringComparison.OrdinalIgnoreCase))
            .Select(r => new WorkspaceHeldResourceDto
            {
                Id = r.Id,
                ResourceType = r.ResourceType,
                ResourceId = r.ResourceId,
                Name = r.Name,
                Relationship = r.Relationship,
                AttachedAt = r.CreateDate,
                AttachedByUserId = r.AddedByUserId,
            })
            .ToList();

        WorkspaceResourceRoutesLog.ResourcesListed(Logger, request.Name, rows.Count);
        return GenericResult<List<WorkspaceHeldResourceDto>>.Success(rows);
    }

    private IGenericResult<List<WorkspaceHeldResourceDto>> Hidden(string name)
    {
        WorkspaceResourceRoutesLog.ResourcesHidden(Logger, name);
        return GenericResult<List<WorkspaceHeldResourceDto>>.Success([]);
    }

    // Each filter the request states, as its collection names it; a stated value the collection does not know is refused with the values it does.
    private IGenericResult<(string? Relationship, string? ResourceType)> Filters(ListWorkspaceResourcesRequest request)
    {
        string? relationship = null;
        if (request.Relationship is not null)
        {
            var found = WorkspaceResourceRelationships.ByName(request.Relationship);
            if (ReferenceEquals(found, WorkspaceResourceRelationships.NotFound))
            {
                return GenericResult<(string?, string?)>.Failure(
                    WorkspacesResultCodes.ByName("WorkspaceLifecycleValueInvalid"), Logger,
                    ResultDetails.Create("name", request.Name, "field", "relationship", "value", request.Relationship));
            }

            relationship = found.Name;
        }

        string? resourceType = null;
        if (request.ResourceType is not null)
        {
            var kind = WorkspaceItemTypes.ByName(request.ResourceType);
            if (ReferenceEquals(kind, WorkspaceItemTypes.NotFound))
            {
                return GenericResult<(string?, string?)>.Failure(
                    WorkspacesResultCodes.ByName("WorkspaceItemTypeUnknown"), Logger,
                    ResultDetails.Create(
                        "name", request.Name,
                        "value", request.ResourceType,
                        "kinds", string.Join(", ", WorkspaceItemTypes.All().Select(k => k.Name).OrderBy(n => n, StringComparer.Ordinal))));
            }

            resourceType = kind.Name;
        }

        return GenericResult<(string?, string?)>.Success((relationship, resourceType));
    }
}
