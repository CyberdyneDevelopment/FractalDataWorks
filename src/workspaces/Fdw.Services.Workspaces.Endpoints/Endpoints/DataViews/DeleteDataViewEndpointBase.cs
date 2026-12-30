using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Deletes a data view: <c>DELETE /data-views/{Name}</c> (FDW-1032).</summary>
/// <remarks>
/// Only the user who saved a view may delete it, and only while no other view is built on it: a view of a view reads
/// through its parent, so deleting the parent would leave the child with nothing to read. The refusal names the first
/// view in the way. A workspace that attached the view keeps the attachment, which then reads as left out (the read
/// service logs it), the way an attachment to any retired resource does.
/// </remarks>
public abstract class DeleteDataViewEndpointBase : CrudDeleteEndpointBase<DataViewNameRequest>
{
    private readonly IDataSetVariationConfigurationProvider _variations;
    private readonly IAuthenticationContextAccessor _authContext;

    /// <summary>Initializes a new instance of the <see cref="DeleteDataViewEndpointBase"/> class.</summary>
    protected DeleteDataViewEndpointBase(
        ILogger<DeleteDataViewEndpointBase> logger,
        IDataSetVariationConfigurationProvider variations,
        IAuthenticationContextAccessor authContext) : base(logger)
    {
        _variations = variations;
        _authContext = authContext;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "data-views";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(DataViewNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(DataViewNameRequest request, CancellationToken ct)
    {
        var found = await DataViewStore.Find(_variations, request.Name, ct).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue)
            ? found.PassUp<bool>()
            : Result<bool>.Succeeded(foundValue is not null);
    }

    /// <summary>Says whether the caller may delete the view (FDW-2328).</summary>
    /// <param name="view">The view a delete is asked of.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when the caller may; otherwise the refusal.</returns>
    /// <remarks>
    /// The framework's answer is the person who saved the view. Who else may is policy, so it is a rule a developer replaces by overriding
    /// this: the reference API also lets a holder of the right at the view's scope or above delete it, through <c>IScopeAuthority</c>.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result> MayChange(IDataSetVariationImplementationConfiguration view, CancellationToken cancellationToken)
        => Task.FromResult(DataViewStore.OwnedByCaller(_authContext, view, Logger));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(DataViewNameRequest request, CancellationToken ct)
    {
        var found = await DataViewStore.Find(_variations, request.Name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp();

        // The base already established existence, so a null here is an inconsistency, not a 404.
        if (foundValue is not { } view)
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger, ResultDetails.Create("name", request.Name));
        }

        var owned = await MayChange(view, ct).ConfigureAwait(false);
        if (!owned.IsSuccess) return owned;

        var dependent = await DataViewStore.FirstDependent(_variations, view.Id, ct).ConfigureAwait(false);
        if (!dependent.HasSucceeded(out var dependentValue)) return dependent.PassUp();
        if (dependentValue is { } child)
        {
            return Failure.From(WorkspacesResultCodes.ByName("DataViewHasDependents"), Logger, ResultDetails.Create("name", view.Name, "reason", $"the view '{child}' is built on it"));
        }

        return await _variations.Delete(view.Id, ct).ConfigureAwait(false);
    }
}
