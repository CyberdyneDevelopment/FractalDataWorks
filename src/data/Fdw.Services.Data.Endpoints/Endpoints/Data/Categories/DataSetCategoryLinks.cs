using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// How a data set and the category tree meet (FDW-1473): a data set cites a node of the <c>DataSet</c> category tree by identity, a
/// request names one by its stable name, and an answer carries the name and the path. The tree is read when a request is answered; a route reads it at most once per answer it builds.
/// </summary>
public static class DataSetCategoryLinks
{
    private const int AllRows = int.MaxValue - 1;

    /// <summary>Loads the hierarchy data sets are organised in.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="categories">The categories.</param>
    /// <param name="logger">The logger a stored tree that is not sound is reported through.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The tree of the DataSet type, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<CategoryTree>> Tree<TOwner>(ICategoryConfigurationProvider categories, ILogger<TOwner> logger, CancellationToken ct) =>
        CategoryTrees.Load(categories, DataSetCategoryConfiguration.ImplementationName, logger, ct);

    /// <summary>Finds the category a request names.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="tree">The DataSet category tree.</param>
    /// <param name="name">The category's stable name; left out for none.</param>
    /// <param name="logger">The logger the lookup is traced through.</param>
    /// <returns>The category's identity, null when the request names none, or the refusal when no such category exists.</returns>
    [ReturnsResultCodes(20016)]
    public static Result<Guid?> Resolve<TOwner>(CategoryTree tree, string? name, ILogger<TOwner> logger) =>
        CategoryLinks.Resolve(tree, DataSetCategoryConfiguration.ImplementationName, name, logger);

    /// <summary>Writes a data set's category as the API answers it.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="tree">The DataSet category tree.</param>
    /// <param name="categoryId">The identity the data set cites; null when it cites none.</param>
    /// <param name="logger">The logger a fault is written to.</param>
    /// <returns>The name and path, or the fault that says the data set cites a category that is not in the tree.</returns>
    [ReturnsResultCodes(60002)]
    public static Result<CategoryLabel> Label<TOwner>(CategoryTree tree, Guid? categoryId, ILogger<TOwner> logger) =>
        CategoryLinks.Label(tree, DataSetCategoryConfiguration.ImplementationName, categoryId, logger);

    /// <summary>Writes the category of a data set onto its detail answer.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="detail">The detail, mapped from the data set.</param>
    /// <param name="tree">The DataSet category tree.</param>
    /// <param name="categoryId">The identity the data set cites; null when it cites none.</param>
    /// <param name="logger">The logger a fault is written to.</param>
    /// <returns>The detail with its category, or the fault.</returns>
    [ReturnsResultCodes(60002, 91010)]
    public static Result<DataSetDetailResponse> Describe<TOwner>(DataSetDetailResponse detail, CategoryTree tree, Guid? categoryId, ILogger<TOwner> logger)
    {
        var label = Label(tree, categoryId, logger);
        if (!label.HasSucceeded(out var labelValue) || labelValue is null)
        {
            return label.PassUp<DataSetDetailResponse>();
        }

        detail.Category = labelValue.Name;
        detail.CategoryPath = labelValue.Path;
        return Result<DataSetDetailResponse>.Succeeded(detail);
    }

    /// <summary>Reads the tree and finds the category a request names, before anything is written.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="categories">The categories.</param>
    /// <param name="name">The category's stable name; left out for none.</param>
    /// <param name="logger">The logger a stored tree that is not sound is reported through.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The tree and the category's identity (null for none), or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<(CategoryTree Tree, Guid? Id)>> Requested<TOwner>(
        ICategoryConfigurationProvider categories, string? name, ILogger<TOwner> logger, CancellationToken ct) =>
        CategoryLinks.Requested(categories, DataSetCategoryConfiguration.ImplementationName, name, logger, ct);

    /// <summary>Lists the data sets of the kinds asked for that sit under any of the categories asked about; a missing limit leaves that side unlimited.</summary>
    /// <param name="dataSets">The data sets.</param>
    /// <param name="categoryIds">The categories asked about; null for any, or none at all.</param>
    /// <param name="kinds">The kinds asked for, as names <c>DataSetTypes</c> holds; empty for any.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The data sets, read without their children, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<IReadOnlyList<IDataSetImplementationConfiguration>>> Matching(
        IDataSetConfigurationProvider dataSets, IReadOnlyCollection<Guid>? categoryIds, IReadOnlyList<string> kinds, CancellationToken ct) =>
        Matching(dataSets, categoryIds, kinds, ConfigurationReadOptions.Whole, ct);

    /// <summary>Lists the data sets of the kinds asked for that sit under any of the categories asked about, read as the caller states (FDW-6124).</summary>
    /// <param name="dataSets">The data sets.</param>
    /// <param name="categoryIds">The categories asked about; null for any, or none at all.</param>
    /// <param name="kinds">The kinds asked for, as names <c>DataSetTypes</c> holds; empty for any.</param>
    /// <param name="options">Whether the read fills the text another domain supplies; a list that does not show the description states <see cref="ConfigurationReadOptions.WithoutFilledMembers"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The data sets, read without their children, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<IDataSetImplementationConfiguration>>> Matching(
        IDataSetConfigurationProvider dataSets, IReadOnlyCollection<Guid>? categoryIds, IReadOnlyList<string> kinds, ConfigurationReadOptions options, CancellationToken ct)
    {
        var implementations = RequestedDataSetKinds.ImplementationNames(kinds);
        var page = await dataSets.Get(0, AllRows, ConfigurationLevels.RecordOnly, options, ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is null)
        {
            return page.PassUp<IReadOnlyList<IDataSetImplementationConfiguration>>();
        }

        List<IDataSetImplementationConfiguration> found = [];
        await foreach (var dataSet in pageValue.Items.WithCancellation(ct).ConfigureAwait(false))
        {
            var inCategory = categoryIds is null || (dataSet.CategoryId is { } cited && categoryIds.Contains(cited));
            var ofKind = implementations.Count == 0 || implementations.Contains(dataSet.Implementation, StringComparer.OrdinalIgnoreCase);
            if (inCategory && ofKind)
            {
                found.Add(dataSet);
            }
        }

        return !pageValue.Outcome.IsSuccess
            ? pageValue.Outcome.PassUp<IReadOnlyList<IDataSetImplementationConfiguration>>()
            : Result<IReadOnlyList<IDataSetImplementationConfiguration>>.Succeeded(found);
    }

    /// <summary>Lists the data sets that sit under any of the categories, in name order.</summary>
    /// <param name="dataSets">The data sets.</param>
    /// <param name="categoryIds">The categories asked about.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The data sets, read without their children, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<IDataSetImplementationConfiguration>>> Citing(
        IDataSetConfigurationProvider dataSets, IReadOnlyCollection<Guid> categoryIds, CancellationToken ct)
    {
        var page = await dataSets.Get(0, AllRows, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is null)
        {
            return page.PassUp<IReadOnlyList<IDataSetImplementationConfiguration>>();
        }

        List<IDataSetImplementationConfiguration> found = [];
        await foreach (var dataSet in pageValue.Items.WithCancellation(ct).ConfigureAwait(false))
        {
            if (dataSet.CategoryId is { } cited && categoryIds.Contains(cited))
            {
                found.Add(dataSet);
            }
        }

        return !pageValue.Outcome.IsSuccess
            ? pageValue.Outcome.PassUp<IReadOnlyList<IDataSetImplementationConfiguration>>()
            : Result<IReadOnlyList<IDataSetImplementationConfiguration>>.Succeeded(found);
    }
}
