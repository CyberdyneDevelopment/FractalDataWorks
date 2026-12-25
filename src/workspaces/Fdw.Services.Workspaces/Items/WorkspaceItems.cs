using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Lists what a workspace holds: linked items from the workspace's own resource rows, any other type through the source its package registered.</summary>
public sealed class WorkspaceItems : IWorkspaceItems
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IEnumerable<IWorkspaceItemSource> _sources;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceItems"/> class.</summary>
    /// <param name="workspaces">Reads the workspaces.</param>
    /// <param name="access">Decides what the caller may do.</param>
    /// <param name="sources">The sources the host's packages registered, one for each type that has its own.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceItems(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, IEnumerable<IWorkspaceItemSource> sources, ILogger<WorkspaceItems>? logger = null)
    {
        _workspaces = workspaces;
        _access = access;
        _sources = sources;
        _logger = logger ?? NullLogger<WorkspaceItems>.Instance;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<WorkspaceItemPage>> List(string workspaceName, WorkspaceItemsQuery query, CancellationToken cancellationToken = default)
    {
        var itemType = WorkspaceItemTypes.ByName(query.ItemType);
        if (ReferenceEquals(itemType, WorkspaceItemTypes.NotFound))
        {
            return GenericResult<WorkspaceItemPage>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeUnknown"), _logger,
                ResultDetails.Create(
                    "name", workspaceName, "value", query.ItemType,
                    "kinds", string.Join(", ", WorkspaceItemTypes.All().Select(known => known.Name).OrderBy(name => name, StringComparer.Ordinal))));
        }

        var found = await _workspaces.Get(workspaceName, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure) return found.ToNewResult<WorkspaceItemPage>();
        if (found.Value is not { } workspace) return WorkspaceAccessRefusals.Absent<WorkspaceItemPage>(workspaceName, _logger);

        var rights = await _access.ItemRights(workspace, itemType.Name, cancellationToken).ConfigureAwait(false);
        if (rights.IsFailure) return rights.ToNewResult<WorkspaceItemPage>();

        var held = WorkspaceItemAllowance.Check(workspace, itemType, _logger);
        return held.IsFailure
            ? held.ToNewResult<WorkspaceItemPage>()
            : await Page(itemType, new WorkspaceItemsAsked(workspace, rights.Value, query.Search, query.Skip, query.Take), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<bool>> HoldsAny(IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default)
    {
        var page = await Page(
            WorkspaceItemTypes.ByName(itemType), new WorkspaceItemsAsked(workspace, WorkspaceItemRights.All, null, 0, 1), cancellationToken).ConfigureAwait(false);
        return page.IsFailure || page.Value is not { } read ? page.ToNewResult<bool>() : GenericResult<bool>.Success(read.Items.Count > 0);
    }

    private Task<IGenericResult<WorkspaceItemPage>> Page(IWorkspaceItemType itemType, WorkspaceItemsAsked asked, CancellationToken cancellationToken)
    {
        if (!itemType.Listing.ReadByOwnSource)
            return Task.FromResult<IGenericResult<WorkspaceItemPage>>(GenericResult<WorkspaceItemPage>.Success(WorkspaceItemPage.Of(Linked(itemType, asked), asked)));

        var source = _sources.FirstOrDefault(known => string.Equals(known.ItemType, itemType.Name, StringComparison.Ordinal));
        return source is null
            ? Task.FromResult(GenericResult<WorkspaceItemPage>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceItemSourceInvalid"), _logger,
                ResultDetails.Create("itemType", itemType.Name, "reason", "no source is registered for it")))
            : source.List(asked, cancellationToken);
    }

    // The resource rows of the type, and of the types that are part of it: a workspace can hold a path or a container without its store. A thing linked twice, under two
    // relationships, is one item.
    private static IEnumerable<WorkspaceItem> Linked(IWorkspaceItemType itemType, WorkspaceItemsAsked asked)
        => asked.Workspace.Resources
            .Where(row => row.IsCurrent && !row.IsDeleted && IsOf(itemType, WorkspaceItemTypes.ByName(row.ResourceType)))
            .GroupBy(row => (row.ResourceType, row.ResourceId))
            .Select(rows => rows.First())
            .Select(row => new WorkspaceItem(row.ResourceId, row.Name, row.ResourceType, row.AddedByUserId, row.CreateDate, asked.Rights));

    private static bool IsOf(IWorkspaceItemType asked, IWorkspaceItemType row)
        => string.Equals(row.Name, asked.Name, StringComparison.Ordinal) || string.Equals(WorkspaceItemTypes.Governing(row).Name, asked.Name, StringComparison.Ordinal);
}
