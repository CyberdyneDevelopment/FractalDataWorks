using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Reads what the caller can see into a lineage graph, through the same providers and access rules as the map.</summary>
internal sealed class LineageReader
{
    private readonly MapSources _sources;
    private readonly MapScopeSelector _scopes;
    private readonly IFrameworkAuthorizationService _authorization;
    private readonly ILogger<LineageReader> _logger;

    /// <summary>Initializes a new instance of the <see cref="LineageReader"/> class.</summary>
    public LineageReader(
        MapSources sources,
        MapScopeSelector scopes,
        IFrameworkAuthorizationService authorization,
        ILogger<LineageReader> logger)
    {
        _sources = sources;
        _scopes = scopes;
        _authorization = authorization;
        _logger = logger;
    }

    /// <summary>Reads everything the caller can see, or one workspace's share of it, into a graph.</summary>
    /// <param name="workspace">The workspace to read, or nothing for everything the caller can see.</param>
    /// <param name="user">The caller.</param>
    /// <param name="readCategories">Whether each data set names the category it sits under; only the groups ask for it.</param>
    /// <param name="ct">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<LineageGraph>> Read(string? workspace, ClaimsPrincipal user, bool readCategories, CancellationToken ct)
    {
        var selection = await _scopes.Select(workspace, null, ct).ConfigureAwait(false);
        if (!selection.HasSucceeded(out var selectionValue)) return selection.PassUp<LineageGraph>();

        var editing = await MapEditing.Resolve(
            _authorization, new ClaimsPrincipalAuthenticationContext(user), selectionValue!.CanEditScope, ct).ConfigureAwait(false);
        if (!editing.HasSucceeded(out var editingValue)) return editing.PassUp<LineageGraph>();

        return await LineageSnapshot.Load(selectionValue!, _sources, editingValue!, readCategories, _logger, ct).ConfigureAwait(false);
    }

    /// <summary>Finds the path of the data-set category a request names, or nothing when it names none.</summary>
    /// <param name="name">The category's stable name; left out for none.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The category's path, null when no name was given, or the refusal when no such category exists.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string?>> CategoryPath(string? name, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(name)) return Result<string?>.NoValue();

        var tree = await _sources.DataSetCategories(_logger, ct).ConfigureAwait(false);
        if (!tree.HasSucceeded(out var treeValue) || treeValue is null) return tree.PassUp<string?>();

        var id = CategoryLinks.Resolve(treeValue, DataSetCategoryConfiguration.ImplementationName, name, _logger);
        if (!id.HasSucceeded(out var idValue) || idValue is not { } found) return id.PassUp<string?>();

        return treeValue.Find(found) is { } node
            ? Result<string?>.Succeeded(node.Path)
            : Result<string?>.NoValue();
    }

    /// <summary>Finds the objects whose names match, from the domain tables of the scope, without reading the scope into a graph.</summary>
    /// <param name="workspace">The workspace to search in, or nothing for everything the caller can see.</param>
    /// <param name="query">What to find and which page.</param>
    /// <param name="ct">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<LineageSearchPage>> Search(string? workspace, LineageSearchQuery query, CancellationToken ct)
    {
        var selection = await _scopes.Select(workspace, null, ct).ConfigureAwait(false);
        return !selection.HasSucceeded(out var selectionValue)
            ? selection.PassUp<LineageSearchPage>()
            : await LineageSearchReader.Search(selectionValue!, _sources, query, ct).ConfigureAwait(false);
    }
}
