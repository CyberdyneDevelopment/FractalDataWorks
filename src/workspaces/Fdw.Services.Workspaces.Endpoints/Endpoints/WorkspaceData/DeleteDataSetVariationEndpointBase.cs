using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Deletes a variation a workspace owns: <c>DELETE /workspaces/{WorkspaceName}/data-sets/{Name}</c>.
/// </summary>
/// <remarks>
/// <para>
/// The mirror of <see cref="CreateDataSetVariationEndpointBase"/>: the variation is found by the workspace and the name it
/// is known by there (<see cref="DataSetVariationQueries.Named"/>), so a data view, which a workspace does not own, is
/// never reached by this route (it has <c>DELETE /data-views/{Name}</c>).
/// </para>
/// <para>
/// The caller needs to write the workspace, as when detaching a resource. A caller refused that answers what the policy
/// answers, the same whether or not the variation exists, so the route never confirms a name the caller may not touch.
/// The variation is refused while another view is built on it: a view of a view reads through its parent, so deleting
/// the parent would leave the child with nothing to read. The refusal's details name the first view in the way (they are
/// logged); over HTTP the body carries the result code <c>Workspaces-41000</c> with the mapper's generic conflict message,
/// as every refusal does, so the response does not name it.
/// </para>
/// </remarks>
public abstract class DeleteDataSetVariationEndpointBase : CrudDeleteEndpointBase<DeleteDataSetVariationRequest>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IDataSetVariationConfigurationProvider _variations;

    /// <summary>Initializes a new instance of the <see cref="DeleteDataSetVariationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">Resolves the workspace that owns the variation.</param>
    /// <param name="access">Decides whether the caller may write the workspace.</param>
    /// <param name="variations">Finds and deletes the variation.</param>
    protected DeleteDataSetVariationEndpointBase(
        ILogger<DeleteDataSetVariationEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IDataSetVariationConfigurationProvider variations) : base(logger)
    {
        _workspaces = workspaces;
        _access = access;
        _variations = variations;
    }

    /// <inheritdoc />
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>The access policy decides, as it does for creating one, so the platform permission is not the gate (FDW-936).</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{WorkspaceName}/data-sets/{Name}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Delete a variation a workspace owns";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Deletes a data set the workspace owns as a variation of a main data set. Needs write access to the workspace. " +
        "Refused with 409 while another view is built on it.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(DeleteDataSetVariationRequest request) => request.Name;

    /// <inheritdoc />
    /// <remarks>
    /// A caller the workspace refuses is told "found" so that <see cref="Delete"/> answers with the policy's own refusal: an
    /// absent variation and a refused caller must not look different.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(DeleteDataSetVariationRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.WorkspaceName))
            return Result<bool>.Succeeded(false);

        var workspace = await _workspaces.Get(request.WorkspaceName, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<bool>();
        if (workspaceValue is null) return Result<bool>.Succeeded(false);

        var permitted = await _access.MayManageItems(workspaceValue, "DataSet", ct).ConfigureAwait(false);
        if (WorkspaceAccessRefusals.IsRefusal(permitted)) return Result<bool>.Succeeded(true);
        if (!permitted.IsSuccess) return permitted.PassUp<bool>();

        var variation = await DataSetVariationQueries.Named(_variations, workspaceValue.Id, request.Name, ct).ConfigureAwait(false);
        return !variation.HasSucceeded(out var variationValue)
            ? variation.PassUp<bool>()
            : Result<bool>.Succeeded(variationValue is not null);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(DeleteDataSetVariationRequest request, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(request.WorkspaceName, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp();
        if (workspaceValue is null) return WorkspaceAccessRefusals.Absent<bool>(request.WorkspaceName, Logger).WithoutValue();

        var permitted = await _access.MayManageItems(workspaceValue, "DataSet", ct).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted;

        var variation = await DataSetVariationQueries.Named(_variations, workspaceValue.Id, request.Name, ct).ConfigureAwait(false);
        if (!variation.HasSucceeded(out var variationValue)) return variation.PassUp();

        // The base already established existence, so a null here is an inconsistency, not a 404.
        if (variationValue is not { } found)
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger, ResultDetails.Create("name", request.Name));
        }

        var dependent = await DataViewStore.FirstDependent(_variations, found.Id, ct).ConfigureAwait(false);
        if (!dependent.HasSucceeded(out var dependentValue)) return dependent.PassUp();
        if (dependentValue is { } child)
        {
            return Failure.From(WorkspacesResultCodes.ByName("DataViewHasDependents"), Logger, ResultDetails.Create("name", found.VariationName, "reason", $"the view '{child}' is built on it"));
        }

        DataSetVariationLog<CrudDeleteEndpointBase<DeleteDataSetVariationRequest>>.DeletingVariation(Logger, found.VariationName, workspaceValue.Name);
        var deleted = await _variations.Delete(found.Id, ct).ConfigureAwait(false);
        if (deleted.IsFailure) return deleted;

        DataSetVariationLog<CrudDeleteEndpointBase<DeleteDataSetVariationRequest>>.DeletedVariation(Logger, found.VariationName, workspaceValue.Name);
        return deleted;
    }
}
