using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Default <see cref="IWorkspaceReadService"/>: the workspace provider, its access policy and the data
/// set provider, asked in the order that loads nothing outside the caller's grant.
/// </summary>
/// <remarks>
/// Scoped, because the policy reads the calling user off the ambient authentication context.
/// </remarks>
public sealed class WorkspaceReadService : IWorkspaceReadService
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IDataSetVariationConfigurationProvider _variations;
    private readonly ILogger<WorkspaceReadService> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceReadService"/> class.</summary>
    /// <param name="workspaces">Resolves workspaces with their members and resources.</param>
    /// <param name="access">Decides whether the caller may read a workspace.</param>
    /// <param name="dataSets">Resolves the attached data sets and their fields.</param>
    /// <param name="variations">Finds the variations a workspace owns, and the data set each varies.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceReadService(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IDataSetConfigurationProvider dataSets,
        IDataSetVariationConfigurationProvider variations,
        ILogger<WorkspaceReadService>? logger = null)
    {
        _workspaces = workspaces;
        _access = access;
        _dataSets = dataSets;
        _variations = variations;
        _logger = logger ?? NullLogger<WorkspaceReadService>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>> Readable(
        CancellationToken cancellationToken = default)
        => ReadableWorkspaces.Get(_workspaces, _access, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IWorkspaceImplementationConfiguration>> Readable(
        string workspaceName, CancellationToken cancellationToken = default)
    {
        var workspace = await _workspaces.Get(workspaceName, cancellationToken).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace;
        if (workspaceValue is null) return NotReadable(workspaceName);

        var permitted = await _access.MayReadItems(workspaceValue, "DataSet", cancellationToken).ConfigureAwait(false);
        // The policy has already logged the refusal and its reason. The caller is told only what an
        // absent workspace would tell them. Only a refusal is hidden: an undetermined answer or a cancel passes up whole (FDW-6830).
        if (WorkspaceAccessRefusals.IsRefusal(permitted))
            return NotReadable(workspaceName);

        return permitted.IsSuccess
            ? Result<IWorkspaceImplementationConfiguration>.Succeeded(workspaceValue)
            : permitted.PassUp<IWorkspaceImplementationConfiguration>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<ReadableDataSet>>> DataSets(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        WorkspaceReadLog<WorkspaceReadService>.ListingDataSets(_logger, workspace.Name);

        var readable = new List<ReadableDataSet>();
        foreach (var attachment in workspace.Resources.Where(IsCurrentDataSet))
        {
            var dataSet = await _dataSets.Get(attachment.ResourceId, cancellationToken).ConfigureAwait(false);
            if (!dataSet.HasSucceeded(out var dataSetValue))
            {
                // Why Status.IsFailure: a data set that fails to read is left out; a cancel passes up whole (FDW-6830).
                if (!dataSet.IsFailure)
                    return dataSet.PassUp<IReadOnlyList<ReadableDataSet>>();

                WorkspaceReadLog<WorkspaceReadService>.AttachmentLeftOut(_logger, workspace.Name, attachment.Name);
                continue;
            }

            if (dataSetValue is null)
            {
                WorkspaceReadLog<WorkspaceReadService>.AttachmentLeftOut(_logger, workspace.Name, attachment.Name);
                continue;
            }

            // A variation attached as a resource is a data set that reads another (FDW-3638): it runs the data set it varies, filtered.
            var attached = dataSetValue is IDataSetVariationImplementationConfiguration variationAttached
                ? await VariedDataSet(variationAttached.VariationName, variationAttached.BaseDataSetId, variationAttached.ParentVariationId, variationAttached.StoredFilters, cancellationToken).ConfigureAwait(false)
                : Result<ReadableDataSet>.Succeeded(new ReadableDataSet(dataSetValue.Name, dataSetValue, []));
            if (!attached.HasSucceeded(out var attachedValue))
            {
                if (!attached.IsFailure)
                    return attached.PassUp<IReadOnlyList<ReadableDataSet>>();

                WorkspaceReadLog<WorkspaceReadService>.AttachmentLeftOut(_logger, workspace.Name, attachment.Name);
                continue;
            }

            readable.Add(attachedValue!);
        }

        // The variations the workspace owns are read as data sets too, under the names the workspace knows them by.
        var owned = await DataSetVariationQueries.OwnedBy(_variations, workspace.Id, cancellationToken).ConfigureAwait(false);
        if (!owned.HasSucceeded(out var ownedValue)) return owned.PassUp<IReadOnlyList<ReadableDataSet>>();

        foreach (var variation in ownedValue!)
        {
            var varied = await VariedDataSet(variation.VariationName, variation.BaseDataSetId, variation.ParentVariationId, variation.StoredFilters, cancellationToken).ConfigureAwait(false);
            if (!varied.HasSucceeded(out var variedValue))
            {
                if (!varied.IsFailure)
                    return varied.PassUp<IReadOnlyList<ReadableDataSet>>();

                WorkspaceReadLog<WorkspaceReadService>.AttachmentLeftOut(_logger, workspace.Name, variation.VariationName);
                continue;
            }

            readable.Add(variedValue!);
        }

        return Result<IReadOnlyList<ReadableDataSet>>.Succeeded(readable);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ReadableDataSet>> DataSet(
        string workspaceName, string dataSetName, CancellationToken cancellationToken = default)
    {
        WorkspaceReadLog<WorkspaceReadService>.ResolvingDataSet(_logger, workspaceName, dataSetName);

        var workspace = await Readable(workspaceName, cancellationToken).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<ReadableDataSet>();

        var variation = await DataSetVariationQueries.Named(_variations, workspaceValue!.Id, dataSetName, cancellationToken).ConfigureAwait(false);
        if (!variation.HasSucceeded(out var variationValue)) return variation.PassUp<ReadableDataSet>();

        var found = variationValue is { } varied
            ? await VariedDataSet(varied.VariationName, varied.BaseDataSetId, varied.ParentVariationId, varied.StoredFilters, cancellationToken).ConfigureAwait(false)
            : await FindAttachedDataSet(workspaceValue!, dataSetName, cancellationToken).ConfigureAwait(false);
        if (found.HasSucceeded(out var foundValue))
            WorkspaceReadLog<WorkspaceReadService>.DataSetResolved(_logger, workspaceName, dataSetName, foundValue!.ExecutionTarget.Name);

        return found;
    }

    /// <summary>Walks the workspace's DataSet attachments and returns the one whose data set carries the requested name.</summary>
    /// <remarks>
    /// Resolved from the attachments rather than by name first: a lookup by name would load, and on a
    /// broken configuration report an error about, a data set outside the grant. Attachments are few
    /// and the provider caches each read, so walking them costs little.
    /// <para>
    /// An attachment that fails to load does not stop the walk — one broken data set must not take
    /// every other data set in the workspace down with it. Its failure is what the caller gets only
    /// when nothing else matched, since the one that failed may have been the one asked for.
    /// </para>
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ReadableDataSet>> FindAttachedDataSet(
        IWorkspaceImplementationConfiguration workspace, string dataSetName, CancellationToken cancellationToken)
    {
        var firstFailure = Result.Succeeded();
        foreach (var attachment in workspace.Resources.Where(IsCurrentDataSet))
        {
            var dataSet = await _dataSets.Get(attachment.ResourceId, cancellationToken).ConfigureAwait(false);
            if (!dataSet.HasSucceeded(out var dataSetValue))
            {
                // Why Status.IsFailure: a failed read is kept for later and the walk goes on; a cancel passes up whole at once (FDW-6830).
                if (!dataSet.IsFailure)
                    return dataSet.PassUp<ReadableDataSet>();

                if (firstFailure.IsSuccess) firstFailure = dataSet.PassUp();
                continue;
            }

            if (dataSetValue is not { } found || !string.Equals(found.Name, dataSetName, StringComparison.OrdinalIgnoreCase))
                continue;

            return found is IDataSetVariationImplementationConfiguration variationFound
                ? await VariedDataSet(variationFound.VariationName, variationFound.BaseDataSetId, variationFound.ParentVariationId, variationFound.StoredFilters, cancellationToken).ConfigureAwait(false)
                : Result<ReadableDataSet>.Succeeded(new ReadableDataSet(found.Name, found, []));
        }

        if (!firstFailure.IsSuccess) return firstFailure.PassUp<ReadableDataSet>();

        return Failure.From(WorkspacesResultCodes.ByName("WorkspaceDataSetNotAttached"), _logger, ResultDetails.Create("name", workspace.Name, "dataSet", dataSetName));
    }

    /// <summary>The data set a variation runs: the main data set it varies, read as the caller, under the variation's own name.</summary>
    /// <remarks>
    /// A variation holds no fields or sources of its own, so the query runs the main data set it varies, under
    /// the access the workspace gave, narrowed by the stored filter of the view and of every view above it. The main data set is read as the caller: one row-level security hides
    /// answers like an absent data set, so a variation never confirms what the caller cannot see.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ReadableDataSet>> VariedDataSet(
        string variationName, Guid baseDataSetId, Guid? parentVariationId, string? storedFilters, CancellationToken cancellationToken)
    {
        var main = await _dataSets.Get(baseDataSetId, cancellationToken).ConfigureAwait(false);
        if (!main.HasSucceeded(out var mainValue)) return main.PassUp<ReadableDataSet>();

        if (mainValue is not { } found)
            return Failure.From(WorkspacesResultCodes.ByName("DataSetNotVisible"), _logger, ResultDetails.Create("dataSet", variationName));

        var filters = await DataSetVariationChain.StoredFilters(_variations, parentVariationId, variationName, storedFilters, _logger, cancellationToken).ConfigureAwait(false);
        return !filters.HasSucceeded(out var filtersValue)
            ? filters.PassUp<ReadableDataSet>()
            : Result<ReadableDataSet>.Succeeded(new ReadableDataSet(variationName, found, filtersValue!));
    }

    private static bool IsCurrentDataSet(WorkspaceResourceConfiguration resource) =>
        resource.IsCurrent && !resource.IsDeleted
        && string.Equals(resource.ResourceType, "DataSet", StringComparison.Ordinal);

    [ReturnsResultCodes(30002)]
    private Result<IWorkspaceImplementationConfiguration> NotReadable(string workspaceName)
        => Failure.From(WorkspacesResultCodes.ByName("WorkspaceNotReadable"), _logger, ResultDetails.Create("name", workspaceName));
}
