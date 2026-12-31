using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Renames, describes or moves a category (FDW-1465). Its name and its type never change.</summary>
public abstract class UpdateCategoryEndpointBase : CrudUpdateEndpointBase<CategoryPayload, CategoryPayload>
{
    private readonly ICategoryConfigurationProvider _categories;

    /// <summary>Initializes a new instance of the <see cref="UpdateCategoryEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="categories">The categories.</param>
    protected UpdateCategoryEndpointBase(ILogger<UpdateCategoryEndpointBase> logger, ICategoryConfigurationProvider categories)
        : base(logger)
    {
        _categories = categories;
    }

    /// <inheritdoc />
    protected override string ResourceName => "categories";

    /// <inheritdoc />
    protected override string Route => "/categories/{Name}";


    /// <inheritdoc />
    protected override string EndpointSummary => "Rename, describe or move a category";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Replaces the display name, description and parent of a category with those in the body, and states its type again as it is. parent names the category it moves under (of the same type), or is left out to make it the top of a hierarchy. A move that would put a category under itself or under a category below it is refused.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(CategoryPayload request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<CategoryPayload?>> FindForUpdate(CategoryPayload request, CancellationToken ct) =>
        CategoryReads.Find(_categories, request.Name, Logger, ct);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<CategoryPayload>> Update(CategoryPayload request, CategoryPayload existing, CancellationToken ct)
    {
        if (!string.Equals(request.Type, existing.Type, StringComparison.Ordinal))
        {
            return CategoryRefusal.Of<CategoryPayload>($"the category '{request.Name}' is a {existing.Type} category and its type never changes", Logger);
        }

        var tree = await CategoryTrees.Load(_categories, Logger, ct).ConfigureAwait(false);
        if (!tree.HasSucceeded(out var treeValue) || treeValue is null)
        {
            return tree.PassUp<CategoryPayload>();
        }

        var parent = CategoryRules.Parent(request, treeValue, Logger, treeValue.Find(existing.Id)?.Node.ParentId);
        if (!parent.HasSucceeded(out var parentValue))
        {
            return parent.PassUp<CategoryPayload>();
        }

        var scope = ParentScope(treeValue, existing.Id, parentValue);
        if (!scope.IsSuccess)
        {
            return scope.PassUp<CategoryPayload>();
        }

        var move = CategoryRules.Move(treeValue, existing.Id, parentValue, Logger);
        if (!move.IsSuccess)
        {
            return move.PassUp<CategoryPayload>();
        }

        var stored = await _categories.Get(request.Name, ct).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue) || storedValue is not { } category)
        {
            return !stored.IsNone
                ? stored.PassUp<CategoryPayload>()
                : Failure.From(ServicesResultCodes.ByName("ConfigurationNotFound"), Logger);
        }

        CategoryEndpointLog<CrudUpdateEndpointBase<CategoryPayload, CategoryPayload>>.Changing(Logger, request.Name, request.DisplayName, request.Parent);
        category.DisplayName = request.DisplayName;
        category.Description = request.Description;
        category.ParentCategoryId = parentValue;
        var saved = await _categories.Update(category, CategoryDomainConfiguration.DomainName, existing.Type, request.Name, ct).ConfigureAwait(false);
        return !saved.IsSuccess
            ? saved.PassUp<CategoryPayload>()
            : await CategoryReads.Read(_categories, request.Name, Logger, ct).ConfigureAwait(false);
    }

    // Only a category that is given a new parent is checked: one that already sits under a parent keeps it for an edit of its other fields.
    [ReturnsResultCodes(20016)]
    private Result ParentScope(CategoryTree tree, Guid categoryId, Guid? parentId)
    {
        if (tree.Find(categoryId) is not { } held)
        {
            return CategoryRefusal.Of("the category is not in the tree", Logger);
        }

        if (parentId == held.Node.ParentId)
        {
            return Result.Succeeded();
        }

        return held.Node.TenantId is { } tenantId
            ? CategoryRules.Scope(tree, parentId, tenantId, held.Node.VisibilityGroupId, Logger)
            : CategoryRefusal.Of("the category is not in a tenant", Logger);
    }
}
