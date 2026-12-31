using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Data;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// How a thing that sits under a category and the category tree of its type meet (FDW-1473, FDW-1466): a request names a category by
/// its stable name, an answer carries the name and the path. A data set, a glossary term and whatever follows cite a category by
/// identity and use this with their own category type.
/// </summary>
public static class CategoryLinks
{
    /// <summary>Reads the tree of one category type and finds the category a request names, before anything is written.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="categories">The categories.</param>
    /// <param name="type">The category type the thing sits under, an implementation name from <c>CategoryTypes</c>.</param>
    /// <param name="name">The category's stable name; left out for none.</param>
    /// <param name="logger">The logger a stored tree that is not sound is reported through.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tree and the category's identity (null for none), or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<(CategoryTree Tree, Guid? Id)>> Requested<TOwner>(
        ICategoryConfigurationProvider categories, string type, string? name, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var tree = await CategoryTrees.Load(categories, type, logger, cancellationToken).ConfigureAwait(false);
        if (!tree.HasSucceeded(out var treeValue) || treeValue is null)
        {
            return tree.PassUp<(CategoryTree, Guid?)>();
        }

        var id = Resolve(treeValue, type, name, logger);
        return !id.HasSucceeded(out var idValue)
            ? id.PassUp<(CategoryTree, Guid?)>()
            : Result<(CategoryTree Tree, Guid? Id)>.Succeeded((treeValue, idValue));
    }

    /// <summary>Finds the category a request names.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="tree">The tree of the type.</param>
    /// <param name="type">The category type, which a refusal names.</param>
    /// <param name="name">The category's stable name; left out for none.</param>
    /// <param name="logger">The logger the lookup is traced through.</param>
    /// <returns>The category's identity, null when the request names none, or the refusal when no such category exists.</returns>
    [ReturnsResultCodes(20016)]
    public static Result<Guid?> Resolve<TOwner>(CategoryTree tree, string type, string? name, ILogger<TOwner> logger)
    {
        // Left out or empty means none; whitespace is a name like any other and is refused when no category has it.
        if (string.IsNullOrEmpty(name))
        {
            CategoryTreeLog<TOwner>.NoneNamed(logger, type);
            return Result<Guid?>.NoValue();
        }

        CategoryTreeLog<TOwner>.Resolving(logger, type, name);

        if (tree.IsAmbiguous(name))
        {
            return Failure.From(DataSetsResultCodes.ByName("CategoryInvalid"),
                logger, ResultDetails.Create("reason", $"'{name}' is a category of more than one tenant or organisation, so the name alone does not say which"));
        }

        if (tree.FindByName(name) is { } found)
        {
            CategoryTreeLog<TOwner>.Resolved(logger, type, name, found.Node.Id);
            return Result<Guid?>.Succeeded(found.Node.Id);
        }

        return Failure.From(DataSetsResultCodes.ByName("CategoryInvalid"), logger, ResultDetails.Create("reason", $"'{name}' is not a category of the {type} type"));
    }

    /// <summary>Writes the category a thing cites as the API answers it.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="tree">The tree of the type.</param>
    /// <param name="type">The category type, which a fault names.</param>
    /// <param name="categoryId">The identity the thing cites; null when it cites none.</param>
    /// <param name="logger">The logger a fault is written to.</param>
    /// <returns>The name and path, or the fault that says the thing cites a category that is not in the tree.</returns>
    [ReturnsResultCodes(60002)]
    public static Result<CategoryLabel> Label<TOwner>(CategoryTree tree, string type, Guid? categoryId, ILogger<TOwner> logger)
    {
        if (categoryId is not { } id)
        {
            return Result<CategoryLabel>.Succeeded(new CategoryLabel(null, null));
        }

        // A thing that cites a category that is gone is a fault in the store, not in the request: it is the stored tree that is not
        // sound, so it answers the unsound-tree code (HTTP 500) and is logged.
        if (tree.Find(id) is not { } node)
        {
            return Failure.From(DataSetsResultCodes.ByName("CategoryTreeUnsound"), logger, ResultDetails.Create("reason", $"something sits under the category {id}, which is not in the {type} category tree"));
        }

        CategoryTreeLog<TOwner>.Labelled(logger, type, id, node.Path);
        return Result<CategoryLabel>.Succeeded(new CategoryLabel(node.Node.Name, node.Path));
    }

    /// <summary>
    /// Checks, before a thing is written, that everyone who can read the thing can read the category it is filed under (FDW-9615): the scope rule
    /// a category's parent meets (<see cref="CategoryScope"/>). Without it a reader of the thing would meet a category it cannot read, which
    /// <see cref="Label"/> answers as an unsound tree.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="tree">The tree of the type, as the writer reads it.</param>
    /// <param name="type">The category type, which a refusal names.</param>
    /// <param name="categoryId">The category the thing is to sit under; null when it sits under none.</param>
    /// <param name="tenantId">The tenant the thing is written in.</param>
    /// <param name="visibilityGroupId">The organisation the thing belongs to; null when it belongs to the whole tenant.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or the refusal (CategoryInvalid) that names the category.</returns>
    [ReturnsResultCodes(20016)]
    public static Result Scoped<TOwner>(CategoryTree tree, string type, Guid? categoryId, Guid tenantId, Guid? visibilityGroupId, ILogger<TOwner> logger)
    {
        if (categoryId is not { } id)
        {
            return Result.Succeeded();
        }

        if (tree.Find(id) is not { } held)
        {
            return Failure.From(
                DataSetsResultCodes.ByName("CategoryInvalid"), logger,
                ResultDetails.Create("reason", $"the category {id} is not in the {type} category tree"));
        }

        if (!CategoryScope.Covers(held.Node, tenantId, visibilityGroupId))
        {
            return Failure.From(
                DataSetsResultCodes.ByName("CategoryInvalid"), logger,
                ResultDetails.Create(
                    "reason",
                    $"the category '{held.Node.Name}' belongs to another tenant or organisation, so people who can read what is filed under it could not read it"));
        }

        CategoryTreeLog<TOwner>.Scoped(logger, type, id);
        return Result.Succeeded();
    }
}
