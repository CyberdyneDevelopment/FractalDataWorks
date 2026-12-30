using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Chooses what a map or lineage request reads: everything the caller can see, one organization, or one workspace.</summary>
internal sealed class MapScopeSelector
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly ILogger<MapScopeSelector> _logger;

    /// <summary>Initializes a new instance of the <see cref="MapScopeSelector"/> class.</summary>
    public MapScopeSelector(IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, ILogger<MapScopeSelector> logger)
    {
        _workspaces = workspaces;
        _access = access;
        _logger = logger;
    }

    /// <summary>Picks the scope the request names; naming two is refused.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<MapSelection>> Select(string? workspace, Guid? organization, CancellationToken ct)
    {
        if (workspace is not null && organization is not null)
            return MapRequestRefusals.Invalid<MapSelection>(_logger, "name one scope: workspace or organization, not both");

        if (workspace is not null)
        {
            return string.IsNullOrWhiteSpace(workspace)
                ? MapRequestRefusals.Invalid<MapSelection>(_logger, "workspace is blank")
                : await Workspace(workspace, ct).ConfigureAwait(false);
        }

        if (organization is { } organizationId)
        {
            return organizationId == Guid.Empty
                ? MapRequestRefusals.Invalid<MapSelection>(_logger, "organization is the empty id")
                : Result<MapSelection>.Succeeded(new OrganizationMapSelection(organizationId, _logger));
        }

        return Result<MapSelection>.Succeeded(new EverythingMapSelection());
    }

    /// <summary>
    /// Gets the workspace each data set sits in, by the data set's id (FDW-4345): the workspace that owns it, read from the workspaces the caller may view
    /// in one paged read, whatever scope the map is drawn for.
    /// </summary>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>
    /// The data sets owned by a workspace the caller may view. A workspace that only uses or produces a data set is not its workspace, and a data set owned by
    /// none, or by one the caller may not view, is absent. A data set owned by several workspaces (the table allows it) is named by the first the read reaches.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, MapWorkspaceRef>>> DataSetWorkspaces(CancellationToken ct)
    {
        var owns = WorkspaceResourceRelationships.ByName("Owns").Name;
        var found = new Dictionary<Guid, MapWorkspaceRef>();
        var skip = 0;
        while (true)
        {
            var page = await _workspaces.Get(skip, MapSources.PageSize, ConfigurationLevels.Children, ct).ConfigureAwait(false);
            if (!page.HasSucceeded(out var pageValue)) return page.PassUp<IReadOnlyDictionary<Guid, MapWorkspaceRef>>();

            await foreach (var workspace in pageValue!.Items.WithCancellation(ct).ConfigureAwait(false))
            {
                var permitted = await _access.ItemAccess(workspace, ct).ConfigureAwait(false);
                if (!permitted.HasSucceeded(out var permittedValue) || permittedValue is not { } items)
                {
                    if (WorkspaceAccessRefusals.Hides(permitted)) continue;
                    return permitted.PassUp<IReadOnlyDictionary<Guid, MapWorkspaceRef>>();
                }

                if (!items.On(MapKinds.DataSet).MayView) continue;

                foreach (var resource in workspace.Resources.Where(r =>
                    string.Equals(r.ResourceType, MapKinds.DataSet, StringComparison.Ordinal) && string.Equals(r.Relationship, owns, StringComparison.Ordinal)))
                    found.TryAdd(resource.ResourceId, new MapWorkspaceRef(workspace.Id, workspace.Name));
            }

            if (!pageValue.Outcome.IsSuccess) return pageValue.Outcome.PassUp<IReadOnlyDictionary<Guid, MapWorkspaceRef>>();
            if (!pageValue.HasMore) return Result<IReadOnlyDictionary<Guid, MapWorkspaceRef>>.Succeeded(found);

            skip += MapSources.PageSize;
        }
    }

    // A workspace the caller may not view answers exactly as one that does not exist, so a name cannot be probed for
    // (FDW-936). An access decision that could not be made is passed on, not read as "hidden".
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<MapSelection>> Workspace(string name, CancellationToken ct)
    {
        var found = await _workspaces.Get(name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<MapSelection>();
        if (foundValue is null) return WorkspaceAccessRefusals.Absent<MapSelection>(name, _logger);

        var permitted = await _access.ItemAccess(foundValue, ct).ConfigureAwait(false);
        if (!permitted.HasSucceeded(out var permittedValue) || permittedValue is not { } items)
        {
            return WorkspaceAccessRefusals.Hides(permitted)
                ? WorkspaceAccessRefusals.Absent<MapSelection>(name, _logger)
                : permitted.PassUp<MapSelection>();
        }

        // Whether the caller may change the workspace is the policy's own decision, not a guess from the view decision.
        // One that could not be made, or a cancel, is passed on, not read as "no" (FDW-6830): only a refusal is "no".
        var write = await _access.MayWrite(foundValue, ct).ConfigureAwait(false);
        if (write.IsCancelled)
            return write.PassUp<MapSelection>();

        if (!write.IsSuccess && !WorkspaceAccessRefusals.IsRefusal(write))
            return write.PassUp<MapSelection>();

        return Result<MapSelection>.Succeeded(new WorkspaceMapSelection(foundValue, items, _logger, write.IsSuccess));
    }
}
