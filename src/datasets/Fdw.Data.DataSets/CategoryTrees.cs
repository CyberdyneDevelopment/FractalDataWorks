using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>Reads the category tree (FDW-1465): every node, in one query on the domain table, built into a tree.</summary>
public static class CategoryTrees
{
    private const int AllRows = int.MaxValue - 1;

    /// <summary>Loads every category of the current tenant and the platform, of every type.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="categories">The categories.</param>
    /// <param name="logger">The logger a stored tree that is not sound is reported through.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tree, or the failure that says why the read failed or the stored nodes do not make a tree.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<CategoryTree>> Load<TOwner>(
        ICategoryConfigurationProvider categories, ILogger<TOwner> logger, CancellationToken cancellationToken = default) =>
        Read(categories, new DomainQuery(null, null, 0, AllRows, false, null), "every-type", logger, cancellationToken);

    /// <summary>
    /// Loads the categories of one type, which is the hierarchy a service for that type uses (the data set service asks for DataSet).
    /// The type is a condition of the one query, so only that type's rows are read.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="categories">The categories.</param>
    /// <param name="type">The category type, an implementation name from <c>CategoryTypes</c>.</param>
    /// <param name="logger">The logger a stored tree that is not sound is reported through.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tree of that type, or the failure that says why the read failed or the stored nodes do not make a tree.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<CategoryTree>> Load<TOwner>(
        ICategoryConfigurationProvider categories, string type, ILogger<TOwner> logger, CancellationToken cancellationToken = default) =>
        Read(
            categories,
            new DomainQuery(
                new FilterExpression
                {
                    Root = new FilterCondition
                    {
                        PropertyName = nameof(CategoryDomainConfiguration.Implementation),
                        Operator = FilterOperators.ByName("Equal"),
                        Value = type,
                    },
                },
                null, 0, AllRows, false, null),
            type,
            logger,
            cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<CategoryTree>> Read<TOwner>(
        ICategoryConfigurationProvider categories, DomainQuery query, string scope, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var page = await categories.Get(query, cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is null)
        {
            return page.PassUp<CategoryTree>();
        }

        List<CategoryNode> nodes = [];
        await foreach (var row in pageValue.Items.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (string.IsNullOrWhiteSpace(row.Name) || string.IsNullOrWhiteSpace(row.DisplayName) || string.IsNullOrWhiteSpace(row.Implementation))
            {
                return Failure.From(DataSetsResultCodes.ByName("CategoryTreeUnsound"), logger, ResultDetails.Create("reason", $"the stored category {row.Id} has no name, display name or type"));
            }

            nodes.Add(new CategoryNode(row.Id, row.ParentCategoryId, row.Name, row.DisplayName, row.Description, row.Implementation, row.TenantId, row.VisibilityGroupId));
        }

        if (!pageValue.Outcome.IsSuccess)
        {
            return pageValue.Outcome.PassUp<CategoryTree>();
        }

        var tree = CategoryTree.TryBuild(nodes, out var problems);
        if (tree is null)
        {
            return Failure.From(DataSetsResultCodes.ByName("CategoryTreeUnsound"), logger, ResultDetails.Create("reason", string.Join("; ", problems)));
        }

        CategoryTreeLog<TOwner>.TreeRead(logger, scope, nodes.Count, tree.Roots.Count);
        return Result<CategoryTree>.Succeeded(tree);
    }

    /// <summary>
    /// Finds the categories a request selects (FDW-8147), in one query on the category table: of the type asked for, of the identities asked for, and those whose
    /// name, display name or description says the searched text, as far as the <c>DescriptionSearchReach</c> setting reaches.
    /// </summary>
    /// <param name="categories">The category domain.</param>
    /// <param name="type">The category type the request limits the tree to; null for every type.</param>
    /// <param name="ids">The categories asked for by identity; empty for any.</param>
    /// <param name="search">The text looked for and how; null when the request searches nothing.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The identities found, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlySet<Guid>>> Found(
        ICategoryConfigurationProvider categories, string? type, IReadOnlyCollection<Guid> ids, DomainSearch? search, CancellationToken cancellationToken = default)
    {
        var page = await categories.Get(new DomainQuery(Selection(type, ids), null, 0, AllRows, false, search), cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } read)
        {
            return page.PassUp<IReadOnlySet<Guid>>();
        }

        HashSet<Guid> found = [];
        await foreach (var row in read.Items.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            found.Add(row.Id);
        }

        return !read.Outcome.IsSuccess ? read.Outcome.PassUp<IReadOnlySet<Guid>>() : Result<IReadOnlySet<Guid>>.Succeeded(found);
    }

    // The type and the identities a request asks for, both conditions of the one query; none when it asks for neither.
    private static FilterExpression? Selection(string? type, IReadOnlyCollection<Guid> ids)
    {
        List<IFilterNode> conditions = [];
        if (type is not null)
        {
            conditions.Add(new FilterCondition { PropertyName = nameof(CategoryDomainConfiguration.Implementation), Operator = FilterOperators.ByName("Equal"), Value = type });
        }

        if (ids.Count > 0)
        {
            conditions.Add(new FilterCondition { PropertyName = nameof(CategoryDomainConfiguration.Id), Operator = FilterOperators.ByName("In"), Value = ids.Cast<object?>().ToList() });
        }

        return conditions.Count switch
        {
            0 => null,
            1 => new FilterExpression { Root = conditions[0] },
            _ => new FilterExpression { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = conditions } },
        };
    }
}
