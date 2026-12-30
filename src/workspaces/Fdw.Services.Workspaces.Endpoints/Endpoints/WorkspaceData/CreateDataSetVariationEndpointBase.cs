using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Creates a data set a workspace owns as a variation of a main data set: <c>POST /workspaces/{WorkspaceName}/data-sets</c>.
/// </summary>
/// <remarks>
/// <para>
/// A variation is its own record (<see cref="DataSetVariationDomainConfiguration"/>), not a data set: it names the
/// workspace that owns it and the main data set it varies, and it holds no fields of its own. The data route runs the
/// main data set when it is asked for the variation, and no data set list or picker shows it (FDW-1022).
/// </para>
/// <para>
/// The caller needs what attaching the main data set needs (<see cref="IWorkspaceAccessPolicy.MayAttachDataSet"/>),
/// because the variation is that data set's content under the workspace's access.
/// </para>
/// <para>
/// The ownership is the record's <c>OwnerWorkspaceId</c>, so there is nothing to attach and nothing to undo: one
/// write. A variation's name is unique within its workspace, so two workspaces can each own a "Students". The
/// provider identifies a member by <c>Name</c> alone, so <c>Name</c> is the workspace's name and the variation's name
/// joined by <c>/</c>, which is why a variation's own name cannot contain one.
/// </para>
/// </remarks>
public abstract class CreateDataSetVariationEndpointBase
    : CrudCreateEndpointBase<CreateDataSetVariationRequest, DataSetVariationResponse>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IDataSetVariationConfigurationProvider _variations;
    private readonly IFilterCalculations? _calculations;

    /// <summary>Initializes a new instance of the <see cref="CreateDataSetVariationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">Resolves the workspace that will own the variation.</param>
    /// <param name="access">Decides whether the caller may write the workspace and attach the data set.</param>
    /// <param name="dataSets">Resolves the main data set.</param>
    /// <param name="variations">Finds and saves the variation.</param>
    /// <param name="calculations">Evaluates the calculations the view's filter names; null when the host has none.</param>
    protected CreateDataSetVariationEndpointBase(
        ILogger<CreateDataSetVariationEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IDataSetConfigurationProvider dataSets,
        IDataSetVariationConfigurationProvider variations,
        IFilterCalculations? calculations = null) : base(logger)
    {
        _calculations = calculations;
        _workspaces = workspaces;
        _access = access;
        _dataSets = dataSets;
        _variations = variations;
    }

    /// <inheritdoc />
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>The access policy decides, as it does for attaching a resource, so the platform permission is not the gate (FDW-936).</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{WorkspaceName}/data-sets";

    /// <inheritdoc />
    protected override string EndpointSummary => "Create a data set in a workspace as a variation of a main data set";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Creates a data set the workspace owns as a variation of a main data set. The name must be unused by the " +
        "workspace's variations and by every data set. Needs what attaching the main data set needs.";

    /// <inheritdoc />
    protected override string GetResourceName(CreateDataSetVariationRequest request) => request.Name;

    /// <inheritdoc />
    /// <remarks>
    /// The caller's right to write the workspace is asked before a conflict is reported: a 409 naming a variation the
    /// caller may not touch would confirm it exists. A refused caller goes on to Create, which refuses them with the
    /// policy's own answer. A variation never shares a name with a data set, so the data route's answer for a name is
    /// never ambiguous.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(CreateDataSetVariationRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.WorkspaceName))
            return Result<bool>.Succeeded(false);

        var workspace = await _workspaces.Get(request.WorkspaceName, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<bool>();
        if (workspaceValue is null) return Result<bool>.Succeeded(false);

        var permitted = await _access.MayAddItems(workspaceValue, "DataSet", ct).ConfigureAwait(false);
        if (WorkspaceAccessRefusals.IsRefusal(permitted)) return Result<bool>.Succeeded(false);
        if (!permitted.IsSuccess) return permitted.PassUp<bool>();

        var variation = await _variations.Get($"{workspaceValue.Name}/{request.Name}", ct).ConfigureAwait(false);
        if (!variation.HasSucceeded(out var variationValue)) return variation.PassUp<bool>();
        if (variationValue is not null) return Result<bool>.Succeeded(true);

        var dataSet = await _dataSets.Get(request.Name, ct).ConfigureAwait(false);
        return !dataSet.HasSucceeded(out var dataSetValue)
            ? dataSet.PassUp<bool>()
            : Result<bool>.Succeeded(dataSetValue is not null);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result> ValidateCreate(CreateDataSetVariationRequest request, CancellationToken ct)
    {
        var invalid = string.IsNullOrWhiteSpace(request.Name) || request.Name.Contains('/', StringComparison.Ordinal) ? "name"
            : string.IsNullOrWhiteSpace(request.BaseDataSetName) && string.IsNullOrWhiteSpace(request.ParentName) ? "baseDataSetName"
            : null;
        if (invalid is not null)
        {
            return Task.FromResult<Result>(Failure.From(WorkspacesResultCodes.ByName("WorkspaceLifecycleValueInvalid"), Logger, ResultDetails.Create("name", request.WorkspaceName, "field", invalid, "value", request.Name)));
        }

        var named = DataSetNames.Check(request.DisplayName, request.Abbreviation, request.Name, Logger);
        return Task.FromResult<Result>(!named.HasSucceeded(out _) ? named.PassUp() : DataClassificationValidator.Validate(request.ClassificationId, Logger));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<DataSetVariationResponse>> Create(
        CreateDataSetVariationRequest request, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(request.WorkspaceName, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<DataSetVariationResponse>();
        if (workspaceValue is null) return WorkspaceAccessRefusals.Absent<DataSetVariationResponse>(request.WorkspaceName, Logger);

        // What the view is a view of: a data set by name, or a view of this workspace by name, whose root data set it shares.
        var based = await DataSetVariationParent.Resolve(_dataSets, _variations, workspaceValue, request, Logger, ct).ConfigureAwait(false);
        if (!based.HasSucceeded(out var basedValue)) return based.PassUp<DataSetVariationResponse>();

        var main = basedValue!.Main;
        var filter = await DataViewFilter.Translate(
            request.Filters,
            main.Fields.Where(f => f.IsCurrent && !f.IsDeleted).ToList(),
            new DataViewRefusals(request.Name, Logger, "DataSetVariationInvalid"),
            _calculations,
            ct).ConfigureAwait(false);
        if (!filter.HasSucceeded(out _)) return filter.PassUp<DataSetVariationResponse>();

        var permitted = await _access.MayAttachDataSet(workspaceValue, main.Id, ct).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted.PassUp<DataSetVariationResponse>();

        DataSetVariationLog<CrudCreateEndpointBase<CreateDataSetVariationRequest, DataSetVariationResponse>>.CreatingVariation(Logger, request.Name, workspaceValue.Name, main.Name);
        var variation = new VariationDataSetConfiguration
        {
            Name = $"{workspaceValue.Name}/{request.Name}",
            VariationName = request.Name,
            ClassificationId = request.ClassificationId,
            OwnerWorkspaceId = workspaceValue.Id,
            // The root data set whatever the parent is, so every view of a data set lists with it and a view of a view runs it.
            BaseDataSetId = main.Id,
            ParentVariationId = basedValue.Parent?.Id,
            StoredFilters = request.Filters,
            // Stamped here for the reason the other creates stamp it: the insert writes every mapped column, so an
            // unset date would overwrite the column default (FDW-793).
            CreatedAt = DateTimeOffset.UtcNow,
        };
        DataSetNames.Set(variation, request.DisplayName, request.Abbreviation);
        var saved = await _variations.Create(variation, variation.Name, ct).ConfigureAwait(false);
        if (!saved.IsSuccess) return saved.PassUp<DataSetVariationResponse>();

        DataSetVariationLog<CrudCreateEndpointBase<CreateDataSetVariationRequest, DataSetVariationResponse>>.CreatedVariation(Logger, request.Name, workspaceValue.Name, main.Name);
        return Result<DataSetVariationResponse>.Succeeded(new DataSetVariationResponse
        {
            Id = variation.Id,
            Name = variation.VariationName,
            DisplayName = variation.DisplayName,
            Abbreviation = variation.Abbreviation,
            WorkspaceName = workspaceValue.Name,
            BaseDataSetName = main.Name,
            ParentName = basedValue.Parent?.VariationName,
            Filters = variation.StoredFilters,
            ClassificationId = variation.ClassificationId,
        });
    }

    /// <inheritdoc />
    protected override Task SendCreatedResponse(DataSetVariationResponse detail, CancellationToken ct)
    {
        return Send.ResponseAsync(detail, 201, ct);
    }
}
