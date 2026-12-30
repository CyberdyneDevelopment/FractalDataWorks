using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Changes a data view: <c>PATCH /data-views/{Name}</c> (FDW-1032).</summary>
/// <remarks>
/// Only the user who saved a view may change it. The change is checked the way a create is -- the chart must still be
/// drawable and the filter must still resolve against the view's root data set -- before anything is written, so a refusal
/// leaves the view as it was read. The data set and the parent view are not changeable.
/// </remarks>
public abstract class UpdateDataViewEndpointBase : CrudUpdateEndpointBase<UpdateDataViewRequest, DataViewResponse>
{
    private readonly IDataSetVariationConfigurationProvider _variations;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IFilterCalculations? _calculations;

    /// <summary>Initializes a new instance of the <see cref="UpdateDataViewEndpointBase"/> class.</summary>
    protected UpdateDataViewEndpointBase(
        ILogger<UpdateDataViewEndpointBase> logger,
        IDataSetVariationConfigurationProvider variations,
        IDataSetConfigurationProvider dataSets,
        IAuthenticationContextAccessor authContext,
        IFilterCalculations? calculations = null) : base(logger)
    {
        _calculations = calculations;
        _variations = variations;
        _dataSets = dataSets;
        _authContext = authContext;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "data-views";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(UpdateDataViewRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataViewResponse?>> FindForUpdate(UpdateDataViewRequest request, CancellationToken ct)
    {
        var found = await DataViewStore.Find(_variations, request.Name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<DataViewResponse?>();
        if (foundValue is not { } view) return Result<DataViewResponse?>.NoValue();

        var parentName = await DataViewStore.ParentName(_variations, view, Logger, ct).ConfigureAwait(false);
        return !parentName.HasSucceeded(out var parentNameValue)
            ? parentName.PassUp<DataViewResponse?>()
            : Result<DataViewResponse?>.Succeeded(DataViewResponseMapper.ToResponse(view, parentNameValue));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataViewResponse>> Update(
        UpdateDataViewRequest request, DataViewResponse existing, CancellationToken ct)
    {
        var found = await DataViewStore.Find(_variations, request.Name, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<DataViewResponse>();
        if (foundValue is not { } view)
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger, ResultDetails.Create("name", request.Name));
        }

        var owned = await MayChange(view, ct).ConfigureAwait(false);
        if (!owned.IsSuccess) return owned.PassUp<DataViewResponse>();

        var refused = await Refusal(request, view, ct).ConfigureAwait(false);
        if (!refused.IsSuccess) return refused.PassUp<DataViewResponse>();

        // After the checks, because the loaded view is the cached instance: a refusal must leave it as it was read.
        Apply(request, view);
        var saved = await _variations.Update(view, view.Name, ct).ConfigureAwait(false);
        if (!saved.IsSuccess) return saved.PassUp<DataViewResponse>();

        return Result<DataViewResponse>.Succeeded(DataViewResponseMapper.ToResponse(view, existing.ParentName));
    }

    /// <summary>Says whether the caller may change the view (FDW-2328).</summary>
    /// <param name="view">The view a change is asked of.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when the caller may; otherwise the refusal.</returns>
    /// <remarks>
    /// The framework's answer is the person who saved the view. Who else may is policy, so it is a rule a developer replaces by overriding
    /// this: the reference API also lets a holder of the right at the view's scope or above change it, through <c>IScopeAuthority</c>.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result> MayChange(IDataSetVariationImplementationConfiguration view, CancellationToken cancellationToken)
        => Task.FromResult(DataViewStore.OwnedByCaller(_authContext, view, Logger));

    /// <summary>The refusal a change that would leave the chart undrawable or the filter unresolvable is answered with, or a success.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Refusal(
        UpdateDataViewRequest request, IDataSetVariationImplementationConfiguration view, CancellationToken ct)
    {
        var refusals = new DataViewRefusals(view.Name, Logger, "DataViewSpecInvalid");
        var main = await _dataSets.Get(view.BaseDataSetId, ct).ConfigureAwait(false);
        if (!main.HasSucceeded(out var mainValue)) return main.PassUp();
        if (mainValue is not { } dataSet)
            return refusals.Invalid<DataViewResponse>($"the data set {view.BaseDataSetId} this view reads no longer exists").WithoutValue();

        var fields = dataSet.Fields.Where(f => f.IsCurrent && !f.IsDeleted).ToList();
        var reason = DataViewChart.Reason(
            request.ChartType is null ? view.ChartType : request.ChartType,
            request.Encoding is null ? view.Encoding : request.Encoding,
            fields);
        if (reason is not null) return refusals.Invalid<DataViewResponse>(reason).WithoutValue();

        var filter = await DataViewFilter.Translate(Filters(request, view), fields, refusals, _calculations, ct).ConfigureAwait(false);
        return filter.WithoutValue();
    }

    // The filter text the view will hold: the request's when it sent one (empty clears), else the view's own.
    private static string? Filters(UpdateDataViewRequest request, IDataSetVariationImplementationConfiguration view)
        => request.Filters is null ? view.StoredFilters : (string.IsNullOrWhiteSpace(request.Filters) ? null : request.Filters);

    // A blank string clears the value to null, as it does for the filter; null leaves it alone.
    private static string? Cleared(string text) => string.IsNullOrWhiteSpace(text) ? null : text;

    // A null field is left alone: that is what PATCH means.
    private static void Apply(UpdateDataViewRequest request, IDataSetVariationImplementationConfiguration view)
    {
        if (request.DisplayName is { } displayName) view.DisplayName = Cleared(displayName);
        if (request.Description is { } description) view.Description = string.IsNullOrWhiteSpace(description) ? string.Empty : description;
        if (request.Encoding is { } encoding) view.Encoding = DataViewChart.Given(encoding);
        if (request.ChartType is { } chartType) view.ChartType = DataViewChart.Given(chartType);
        view.StoredFilters = Filters(request, view);
    }
}
