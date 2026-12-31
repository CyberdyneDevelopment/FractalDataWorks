using Fdw.Services.Tags.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Tags;
using Fdw.Services.Tags.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>
/// The tags an annotation shows and accepts are the tags of the data set it names (FDW-3763): the annotation holds no tag of its own, and the
/// data set is found by the annotation's <c>DataSetName</c>.
/// </summary>
/// <remarks>
/// An annotation names its data set by name, so the data set is looked up by name; one that is not there fails with a not-found, never an
/// empty list. A text with no tag yet becomes a tenant tag of the caller's tenant when it is put on the data set, as the old free-text tags
/// were made by being written; a tag the request leaves out is taken off. Case is not significant, as it is not for tag names.
/// </remarks>
internal static class DataSetAnnotationTags
{
    private const string DataSetKind = "DataSet";

    /// <summary>Reads the tag names of the data set an annotation names.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="tags">The Tags service.</param>
    /// <param name="dataSets">Finds the data set by name.</param>
    /// <param name="dataSetName">The annotation's data set name.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The tag names; a failure when the data set is not there or the tags cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IList<string>>> Read<TOwner>(
        ITagService tags, IDataSetConfigurationProvider dataSets, string dataSetName, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var dataSetId = await Find(dataSets, dataSetName, logger, cancellationToken).ConfigureAwait(false);
        if (!dataSetId.HasSucceeded(out var dataSetIdValue))
        {
            return dataSetId.PassUp<IList<string>>();
        }

        var names = await tags.TagsOf(DataSetKind, dataSetIdValue, cancellationToken).ConfigureAwait(false);
        return !names.HasSucceeded(out var namesValue) || namesValue is null
            ? names.PassUp<IList<string>>()
            : Result<IList<string>>.Succeeded([.. namesValue]);
    }

    /// <summary>Makes the tags of the data set an annotation names equal to a list.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="tags">The Tags service.</param>
    /// <param name="dataSets">Finds the data set by name.</param>
    /// <param name="authentication">The caller's authentication context: the tenant a new tag is made in.</param>
    /// <param name="dataSetName">The annotation's data set name.</param>
    /// <param name="wanted">The tag texts the request carries; none takes every tag off.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; the first failure otherwise. The steps already made stay made, each is safe to repeat.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Replace<TOwner>(
        ITagService tags,
        IDataSetConfigurationProvider dataSets,
        IAuthenticationContextAccessor authentication,
        string dataSetName,
        IEnumerable<string>? wanted,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        if (authentication.Current is not { ActiveTenantId: { } tenantId })
        {
            return Failure.From(DataSetAnnotationLog<TOwner>.TagsCallerHasNoTenant(logger, dataSetName));
        }

        var dataSetId = await Find(dataSets, dataSetName, logger, cancellationToken).ConfigureAwait(false);
        if (!dataSetId.HasSucceeded(out var dataSetIdValue))
        {
            return dataSetId.PassUp();
        }

        var current = await tags.TagsOf(DataSetKind, dataSetIdValue, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null)
        {
            return current.PassUp();
        }

        var texts = (wanted ?? []).Select(text => text.Trim()).Where(text => text.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var name in currentValue.Where(name => !texts.Contains(name, StringComparer.OrdinalIgnoreCase)))
        {
            var removed = await tags.Unlink(DataSetKind, dataSetIdValue, name, cancellationToken).ConfigureAwait(false);
            if (!removed.IsSuccess)
            {
                return removed;
            }
        }

        foreach (var text in texts.Where(text => !currentValue.Contains(text, StringComparer.OrdinalIgnoreCase)))
        {
            var put = await Put(tags, tenantId, dataSetIdValue, text, cancellationToken).ConfigureAwait(false);
            if (!put.IsSuccess)
            {
                return put;
            }
        }

        return Result.Succeeded();
    }

    // Puts a tag on the data set, making it first as a tenant tag when the tenant has none of that name.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> Put(ITagService tags, Guid tenantId, Guid dataSetId, string name, CancellationToken cancellationToken)
    {
        var linked = await tags.Link(DataSetKind, dataSetId, name, cancellationToken).ConfigureAwait(false);
        if (linked.IsSuccess || linked.Code is not TagNotFoundCode)
        {
            return linked;
        }

        var made = await tags.Create(name, TagOwnerKinds.Tenant.Name, tenantId, null, cancellationToken).ConfigureAwait(false);
        return !made.HasSucceeded(out _)
            ? made.PassUp()
            : await tags.Link(DataSetKind, dataSetId, name, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<Guid>> Find<TOwner>(IDataSetConfigurationProvider dataSets, string dataSetName, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var read = await dataSets.Get(dataSetName, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<Guid>();
        }

        return readValue is { } dataSet
            ? Result<Guid>.Succeeded(dataSet.Id)
            : Failure.From(DataSetAnnotationLog<TOwner>.TagsDataSetNotFound(logger, dataSetName));
    }
}
