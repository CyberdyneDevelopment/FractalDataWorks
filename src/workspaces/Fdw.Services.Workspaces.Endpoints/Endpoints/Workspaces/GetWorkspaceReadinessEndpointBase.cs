using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Reports how much of a workspace is backed by real data.</summary>
/// <remarks>
/// Every number here is counted from stored field bindings. Nothing is estimated and nothing is
/// defaulted: a data set the provider cannot return is reported as blocking rather than silently
/// counted as complete or skipped.
/// </remarks>
public abstract class GetWorkspaceReadinessEndpointBase : CrudGetEndpointBase<WorkspaceNameRequest, WorkspaceReadinessResponse>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="GetWorkspaceReadinessEndpointBase"/> class.</summary>
    protected GetWorkspaceReadinessEndpointBase(
        ILogger<GetWorkspaceReadinessEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IDataSetConfigurationProvider dataSets,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _workspaces = workspaces;
        _dataSets = dataSets;
        _access = access;
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>Viewing a workspace is decided by <see cref="IWorkspaceAccessPolicy.MayView"/>, not by a platform permission alone (FDW-936).</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/readiness";

    /// <inheritdoc />
    protected override string EndpointSummary => "Get a workspace's readiness";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Counts the workspace's data sets by how much of each is bound to real data.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(WorkspaceNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceReadinessResponse?>> FindByIdentifier(
        WorkspaceNameRequest request, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<WorkspaceReadinessResponse?>();
        if (workspaceValue is null) return Result<WorkspaceReadinessResponse?>.NoValue();

        var permitted = await _access.MayViewItems(workspaceValue, "DataSet", ct).ConfigureAwait(false);
        if (permitted.IsCancelled) return permitted.PassUp<WorkspaceReadinessResponse?>();
        if (!permitted.IsSuccess)
        {
            // Hidden answers as absent; an undetermined decision is passed on.
            return WorkspaceAccessRefusals.Hides(permitted)
                ? Result<WorkspaceReadinessResponse?>.NoValue()
                : permitted.PassUp<WorkspaceReadinessResponse?>();
        }

        var response = new WorkspaceReadinessResponse();
        var blocked = new List<string>();
        var anyFederated = false;

        foreach (var attachment in workspaceValue.Resources.Where(IsDataSet))
        {
            var dataSet = await _dataSets.Get(attachment.ResourceId, ct).ConfigureAwait(false);

            // Why a resource we cannot read counts as blocking rather than being skipped: skipping
            // it would raise readiness by removing the unknown from the denominator, which reports
            // a more complete workspace than anybody can justify. A read that neither succeeded nor failed (a cancel) is no
            // resource at all: it passes up whole (FDW-6830).
            if (dataSet.IsCancelled)
                return dataSet.PassUp<WorkspaceReadinessResponse?>();

            if (!dataSet.HasSucceeded(out var dataSetValue) || dataSetValue is null)
            {
                // Ended here: a data set that cannot be read is counted as proposed.
                dataSet.PassUp().LogAndEnd(reason => WorkspacesAnswerLog<GetWorkspaceReadinessEndpointBase>.ReadinessDataSetNotRead(Logger.ForOwner<GetWorkspaceReadinessEndpointBase>(), attachment.Name, reason.Message));
                var unread = WorkspaceReadinessClasses.ByName("Proposed").Tally(response, blocked, attachment.Name, Logger);
                if (!unread.IsSuccess) return unread.PassUp<WorkspaceReadinessResponse?>();
                continue;
            }

            anyFederated |= string.Equals(dataSetValue.Implementation, "Federated", StringComparison.Ordinal);

            // A calculated field has no source BY DESIGN -- it is not missing a binding, it does not
            // have one. Counting it here would leave every data set containing a calculation
            // permanently short of Bound.
            var bindable = dataSetValue.Fields.Where(f => !f.IsCalculated).ToList();
            var bound = bindable.Count(f => f.BoundContainerFieldId.HasValue);

            response.FieldsDefined += bindable.Count;
            response.FieldsBound += bound;

            var counted = Classify(bindable, bound).Tally(response, blocked, dataSetValue.Name, Logger);
            if (!counted.IsSuccess) return counted.PassUp<WorkspaceReadinessResponse?>();
        }

        // The counts beside the binding scale, one class each (FDW-8984): an upstream failure or cancel ends the report as it was given.
        // They run before the summary, which reads the counts they add.
        foreach (var count in WorkspaceReadinessCounts.All())
        {
            var counted = await count.Count(workspaceValue, response, HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
            if (!counted.IsSuccess) return counted.PassUp<WorkspaceReadinessResponse?>();
        }

        return Summarized(response, blocked, anyFederated);
    }

    // The answer the tallies make: the data sets that block, whether the workspace can be queried, and whether it can be materialized.
    [ReturnsResultCodes]
    private static Result<WorkspaceReadinessResponse?> Summarized(WorkspaceReadinessResponse response, List<string> blocked, bool anyFederated)
    {
        response.BlockedBy = blocked;

        // Stand-ins are what make a sketched set answerable, so a workspace with data sets can be
        // queried before any of them is bound. Materialization is the stricter question: it needs
        // every set actually backed, and a federated set can never be materialized at all.
        response.Queryable = response.Bound + response.Partial + response.Sketched + response.Proposed > 0;
        response.Materializable = blocked.Count == 0 && !anyFederated && response.Bound > 0;

        return Result<WorkspaceReadinessResponse?>.Succeeded(response);
    }

    private static bool IsDataSet(WorkspaceResourceConfiguration resource) =>
        string.Equals(resource.ResourceType, "DataSet", StringComparison.Ordinal);

    /// <summary>Places one data set on the binding scale.</summary>
    /// <param name="bindable">The fields that could be bound — calculated fields already excluded.</param>
    /// <param name="bound">How many of them are.</param>
    private static IWorkspaceReadinessClass Classify(List<DataSetFieldConfiguration> bindable, int bound)
    {
        // No bindable field carrying a type means the set has been named and nothing more. TypeName
        // is checked with IsNullOrEmpty rather than for null because the configuration type still
        // defaults it to string.Empty even though the column is nullable -- see FDW-730.
        if (bindable.Count == 0 || bindable.All(f => string.IsNullOrEmpty(f.TypeName)))
            return WorkspaceReadinessClasses.ByName("Proposed");

        if (bound == 0) return WorkspaceReadinessClasses.ByName("Sketched");
        return WorkspaceReadinessClasses.ByName(bound == bindable.Count ? "Bound" : "Partial");
    }
}
