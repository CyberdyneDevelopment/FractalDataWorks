using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces.Charts;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Creates a data view.</summary>
/// <remarks>
/// A data view is a data set variation a user owns (FDW-1032): a view of a data set, or of another view, with its own
/// filter and a chart to draw it with. It is not a workspace's child and has no workspace owner; membership in a workspace
/// is by <c>WorkspaceResource</c>, as for a data set (DataView is a registered WorkspaceItemTypes option). The create may
/// state the workspace that owns it (<see cref="CreateDataViewRequest.OwningWorkspace"/>, FDW-9475), and the Owns row is then
/// written in the unit that makes the view; otherwise attaching it is a separate call to POST /workspaces/{Name}/resources.
/// <para>
/// A view whose chart cannot be drawn is refused when it is created, not when someone opens it (FDW-1023): the chart type
/// must be one of <see cref="ChartTypes"/>, the bindings must fit one way of binding it, every field they name must be a
/// current field of the root data set of an axis its slot accepts (or take the aggregate the binding names), and the
/// stored filter must resolve against that data set the way the data route resolves it.
/// </para>
/// </remarks>
public abstract class CreateDataViewEndpointBase : CrudCreateEndpointBase<CreateDataViewRequest, DataViewResponse>
{
    private const string NamePattern = "^[a-z0-9][a-z0-9-]{1,62}$";

    private readonly IDataSetVariationConfigurationProvider _variations;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IFilterCalculations? _calculations;

    /// <summary>Initializes a new instance of the <see cref="CreateDataViewEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="variations">Finds and saves the view.</param>
    /// <param name="dataSets">Resolves the data set the view reads.</param>
    /// <param name="authContext">Identifies the caller, who owns the view.</param>
    /// <param name="calculations">Evaluates the calculations the view's filter names; null when the host has none.</param>
    protected CreateDataViewEndpointBase(
        ILogger<CreateDataViewEndpointBase> logger,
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
    protected override string GetResourceName(CreateDataViewRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(CreateDataViewRequest request, CancellationToken ct)
    {
        var result = await _variations.Get(request.Name, ct).ConfigureAwait(false);
        return !result.HasSucceeded(out var resultValue)
            ? result.PassUp<bool>()
            : Result<bool>.Succeeded(resultValue is not null);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The name is letters, digits and dashes, which keeps it from ever meeting the <c>workspace/name</c> form a variation a
    /// workspace owns is keyed by.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> ValidateCreate(CreateDataViewRequest request, CancellationToken ct)
    {
        var refusals = new DataViewRefusals(request.Name, Logger, "DataViewSpecInvalid");
        if (!Regex.IsMatch(request.Name, NamePattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            return refusals.Invalid<bool>("the name is 2 to 63 letters, digits and dashes, starting with a letter or digit").WithoutValue();

        // A name that is a data set and a view cannot be resolved to one thing (FDW-2390), so a view never takes a data set's name.
        var taken = await _dataSets.Get(request.Name, Fdw.Services.Abstractions.ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (!taken.HasSucceeded(out var takenValue))
            return taken.PassUp();

        return takenValue is null
            ? Result.Succeeded()
            : refusals.Invalid<bool>($"a data set already has the name '{request.Name}'").WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataViewResponse>> Create(
        CreateDataViewRequest request, CancellationToken ct)
    {
        if (_authContext.Current is not { } caller)
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger, ResultDetails.Create("name", request.Name, "reason", "no authentication context"));
        }

        if (!Guid.TryParse(caller.UserId, out var ownerUserId))
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger, ResultDetails.Create("name", request.Name, "reason", "UserId is not a Guid"));
        }

        var refusals = new DataViewRefusals(request.Name, Logger, "DataViewSpecInvalid");
        var based = await Based(request, refusals, ct).ConfigureAwait(false);
        if (!based.HasSucceeded(out var basedValue)) return based.PassUp<DataViewResponse>();

        var refused = await Refusal(request, basedValue.Main, refusals, ct).ConfigureAwait(false);
        if (!refused.IsSuccess) return refused.PassUp<DataViewResponse>();

        var view = new VariationDataSetConfiguration
        {
            Name = request.Name,
            VariationName = request.Name,
            DisplayName = request.DisplayName,
            Description = request.Description ?? string.Empty,
            OwnerUserId = ownerUserId,
            // The ROOT data set whatever the parent is, so every view of a data set lists with it and a view of a view runs it.
            BaseDataSetId = basedValue.Main.Id,
            ParentVariationId = basedValue.ParentId,
            Encoding = DataViewChart.Given(request.Encoding),
            StoredFilters = request.Filters,
            ChartType = DataViewChart.Given(request.ChartType),
            // Why stamped here rather than left to the column DEFAULT: the insert writes every mapped column,
            // including ones nobody set, so the unset CLR default (0001-01-01) overwrites DEFAULT
            // (sysdatetimeoffset()) rather than deferring to it. (FDW-793)
            CreatedAt = DateTimeOffset.UtcNow,
            CreateDate = DateTimeOffset.UtcNow,
        };

        // A workspace the request states owns the view, in the unit that makes it, as a DataView (FDW-9475); with none stated it is made in no workspace, as before.
        using var stated = StatedPlacement.State(request.OwningWorkspace, "DataView");
        var saved = await _variations.Create(view, view.Name, ct).ConfigureAwait(false);
        if (!saved.IsSuccess) return saved.PassUp<DataViewResponse>();

        var parentName = await DataViewStore.ParentName(_variations, view, Logger, ct).ConfigureAwait(false);
        return !parentName.HasSucceeded(out var parentNameValue)
            ? parentName.PassUp<DataViewResponse>()
            : Result<DataViewResponse>.Succeeded(DataViewResponseMapper.ToResponse(view, parentNameValue));
    }

    /// <summary>What the new view is a view of: the root data set, and the parent view when it has one.</summary>
    /// <remarks>
    /// A data set by id, or a view by name whose root data set it then shares. A request that names both must name the same
    /// data set. The chain may not pass <see cref="DataSetVariationChain.MaxDepth"/> views, the new one included.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(IDataSetImplementationConfiguration Main, Guid? ParentId)>> Based(
        CreateDataViewRequest request, DataViewRefusals refusals, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ParentName))
        {
            var named = await _dataSets.Get(request.SubjectDataSetId, ct).ConfigureAwait(false);
            if (!named.HasSucceeded(out var namedValue)) return named.PassUp<(IDataSetImplementationConfiguration, Guid?)>();
            // A variation is a data set too (FDW-3638), but the subject is always the root data set: a view of a view names its parent view.
            if (namedValue is IDataSetVariationImplementationConfiguration)
                return refusals.Invalid<(IDataSetImplementationConfiguration, Guid?)>($"{request.SubjectDataSetId} is itself a variation; name it as parentName, not as the subject data set");

            return namedValue is { } dataSet
                ? Result<(IDataSetImplementationConfiguration, Guid?)>.Succeeded((dataSet, null))
                : refusals.Invalid<(IDataSetImplementationConfiguration, Guid?)>($"the subject data set {request.SubjectDataSetId} does not exist");
        }

        var parent = await _variations.Get(request.ParentName, ct).ConfigureAwait(false);
        if (!parent.HasSucceeded(out var parentValue)) return parent.PassUp<(IDataSetImplementationConfiguration, Guid?)>();
        if (parentValue is not { } view)
            return refusals.Invalid<(IDataSetImplementationConfiguration, Guid?)>($"'{request.ParentName}' is not a view this caller can read");

        var ancestors = await DataSetVariationChain.Ancestors(_variations, view.ParentVariationId, request.ParentName, Logger, ct).ConfigureAwait(false);
        if (!ancestors.HasSucceeded(out var ancestorsValue)) return ancestors.PassUp<(IDataSetImplementationConfiguration, Guid?)>();
        if (ancestorsValue!.Count + 2 > DataSetVariationChain.MaxDepth)
            return refusals.Invalid<(IDataSetImplementationConfiguration, Guid?)>($"a chain of views holds at most {DataSetVariationChain.MaxDepth}, and this one would hold more");
        if (request.SubjectDataSetId != Guid.Empty && request.SubjectDataSetId != view.BaseDataSetId)
            return refusals.Invalid<(IDataSetImplementationConfiguration, Guid?)>($"subjectDataSetId is not the data set of its parent view '{request.ParentName}'");

        var main = await _dataSets.Get(view.BaseDataSetId, ct).ConfigureAwait(false);
        if (!main.HasSucceeded(out var mainValue)) return main.PassUp<(IDataSetImplementationConfiguration, Guid?)>();
        return mainValue is { } root
            ? Result<(IDataSetImplementationConfiguration, Guid?)>.Succeeded((root, view.Id))
            : refusals.Invalid<(IDataSetImplementationConfiguration, Guid?)>($"the data set of its parent view '{request.ParentName}' no longer exists");
    }

    /// <summary>The refusal a view whose chart cannot be drawn is answered with, or a success when it can.</summary>
    /// <remarks>
    /// Checked against the root data set as it is now: a field the data set later loses leaves the view saved and the chart
    /// refused when it is queried, by the data route, which names the field.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Refusal(
        CreateDataViewRequest request, IDataSetImplementationConfiguration main, DataViewRefusals refusals, CancellationToken ct)
    {
        var fields = main.Fields.Where(f => f.IsCurrent && !f.IsDeleted).ToList();
        var reason = DataViewChart.Reason(request.ChartType, request.Encoding, fields);
        if (reason is not null) return refusals.Invalid<DataViewResponse>(reason).WithoutValue();

        var filter = await DataViewFilter.Translate(request.Filters, fields, refusals, _calculations, ct).ConfigureAwait(false);
        return filter.WithoutValue();
    }
}
