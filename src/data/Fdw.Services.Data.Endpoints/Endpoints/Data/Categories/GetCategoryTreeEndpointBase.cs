using System.Collections.Generic;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Reads the category tree in one answer: the top-level categories, each the top of one named hierarchy with everything under it
/// (FDW-1465). The platform's hierarchies and the caller's tenant's are both in it.
/// </summary>
public abstract class GetCategoryTreeEndpointBase : Endpoint<CategoryTreeRequest, CategoryTreePayload>
{
    private readonly ICategoryConfigurationProvider _categories;
    private readonly ILogger<GetCategoryTreeEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="GetCategoryTreeEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="categories">The categories.</param>
    protected GetCategoryTreeEndpointBase(ILogger<GetCategoryTreeEndpointBase> logger, ICategoryConfigurationProvider categories)
    {
        _logger = logger ?? NullLogger<GetCategoryTreeEndpointBase>.Instance;
        _categories = categories;
    }

    /// <summary>Gets the policy a caller holds to read the tree.</summary>
    protected virtual string ReadPolicy => "categories:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/categories");
        DontThrowIfValidationFails();
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "Read the category tree";
            s.Description = "Answers the top-level categories in display-name order, each with the categories under it, at any depth. type limits the answer to the hierarchies of one type. A category's path is the display names from the top down, joined by \" / \". " +
                "?q= finds text in a category's name, display name and description, as ?match= says and as far as the DescriptionSearchReach setting reaches, and ?id= " +
                "keeps those ids; the answer is then the categories found and every category above them, still a tree, and each node's found says whether it was found " +
                "or is there only because one below it was.";
        });
    }

    /// <inheritdoc />
    public override async Task HandleAsync(CategoryTreeRequest req, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(req.Type) && ReferenceEquals(CategoryTypes.ByName(req.Type), CategoryTypes.NotFound))
        {
            var (refusedStatus, refusedBody) = ResultHttpStatusMapper.Map(
                CategoryRefusal.Of<bool>($"the type '{req.Type}' is not a category type", _logger), HttpContext);
            await Send.ResultAsync(TypedResults.Json(refusedBody, statusCode: refusedStatus)).ConfigureAwait(false);
            return;
        }

        var answer = await Answer(string.IsNullOrWhiteSpace(req.Type) ? null : req.Type, ct).ConfigureAwait(false);
        if (!answer.HasSucceeded(out var answerValue) || answerValue is not { } payload)
        {
            var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(answer, HttpContext);
            await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(payload, ct).ConfigureAwait(false);
    }

    // The tree the request asks for: every category of the type, or, with ?q= or ?id=, the categories found and every category above them (FDW-8147). The
    // categories found are read in one query; the tree is read once, as without a search, and the ancestors are taken from it, so no read is made per category
    // found. A search the request states wrongly is refused before anything is read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<CategoryTreePayload>> Answer(string? type, CancellationToken ct)
    {
        var search = ListSearch.Parse(HttpContext, _logger);
        if (!search.HasSucceeded(out var searchValue) || searchValue is not { } asked)
            return search.PassUp<CategoryTreePayload>();

        IReadOnlySet<Guid>? found = null;
        if (asked.Search is not null || asked.Ids.Count > 0)
        {
            var read = await CategoryTrees.Found(_categories, type, asked.Ids, asked.Search, ct).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is not { } ids)
                return read.PassUp<CategoryTreePayload>();
            found = ids;
        }

        var tree = type is null
            ? await CategoryTrees.Load(_categories, _logger, ct).ConfigureAwait(false)
            : await CategoryTrees.Load(_categories, type, _logger, ct).ConfigureAwait(false);
        if (!tree.HasSucceeded(out var treeValue) || treeValue is not { } whole)
            return tree.PassUp<CategoryTreePayload>();

        var shown = found is null ? Result<CategoryTree>.Succeeded(whole) : Kept(whole, found);
        if (!shown.HasSucceeded(out var shownValue) || shownValue is not { } kept)
            return shown.PassUp<CategoryTreePayload>();

        CategoryEndpointLog<GetCategoryTreeEndpointBase>.TreeRead(_logger, kept.Roots.Count);
        return Result<CategoryTreePayload>.Succeeded(new CategoryTreePayload { Categories = [.. kept.Roots.Select(root => CategoryMapper.Branch(root, found))] });
    }

    // The categories found and every category above them, as a tree of their own: a found category keeps a child only when the child was found too, or sits
    // above one that was.
    [ReturnsResultCodes(20016)]
    private Result<CategoryTree> Kept(CategoryTree whole, IReadOnlySet<Guid> found)
    {
        Dictionary<Guid, CategoryNode> kept = [];
        foreach (var id in found)
        {
            var node = whole.Find(id);
            while (node is not null && kept.TryAdd(node.Node.Id, node.Node))
                node = node.Node.ParentId is { } parent ? whole.Find(parent) : null;
        }

        var tree = CategoryTree.TryBuild(kept.Values, out var problems);
        return tree is null
            ? CategoryRefusal.Of<CategoryTree>($"the categories found do not make a tree: {string.Join("; ", problems)}", _logger)
            : Result<CategoryTree>.Succeeded(tree);
    }
}
