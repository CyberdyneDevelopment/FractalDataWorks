using Fdw.Data.DataSets.Abstractions;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Reads one category as the API answers it, with its path and the name of its parent.</summary>
public static class CategoryReads
{
    /// <summary>Finds the category.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="categories">The categories.</param>
    /// <param name="name">The category's stable name.</param>
    /// <param name="logger">The logger a stored tree that is not sound is reported through.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The category, or null when the tree has none by that name.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<CategoryPayload?>> Find<TOwner>(
        ICategoryConfigurationProvider categories, string name, ILogger<TOwner> logger, CancellationToken ct)
    {
        var tree = await CategoryTrees.Load(categories, logger, ct).ConfigureAwait(false);
        if (!tree.HasSucceeded(out var treeValue) || treeValue is null)
        {
            return tree.PassUp<CategoryPayload?>();
        }

        if (treeValue.IsAmbiguous(name))
        {
            return CategoryRefusal.Of<CategoryPayload?>($"'{name}' is a category of more than one tenant or organisation, so the name alone does not say which", logger);
        }

        return treeValue.FindByName(name) is { } node
            ? Result<CategoryPayload?>.Succeeded(CategoryMapper.Category(treeValue, node))
            : Result<CategoryPayload?>.NoValue();
    }

    /// <summary>Reads a category that was just saved.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="categories">The categories.</param>
    /// <param name="name">The category's stable name.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The category, or the failure that says it cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<CategoryPayload>> Read<TOwner>(
        ICategoryConfigurationProvider categories, string name, ILogger<TOwner> logger, CancellationToken ct)
    {
        var found = await Find(categories, name, logger, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
        {
            return found.PassUp<CategoryPayload>();
        }

        return foundValue is { } payload
            ? Result<CategoryPayload>.Succeeded(payload)
            : Failure.From(CategoryEndpointLog<TOwner>.SavedButUnreadable(logger, name));
    }
}
