using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions.Results;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Fdw.Conventions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generic base endpoint for updating an existing data set configuration.
/// Delegates all reads and writes to IDataSetConfigurationProvider.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public abstract class UpdateDataSetEndpointBase : CrudUpdateEndpointBase<UpdateDataSetRequest, DataSetDetailResponse>
{
    private readonly IDataSetConfigurationProvider _dataSetProvider;
    private readonly ICategoryConfigurationProvider _categories;
    private readonly IDataStoreConfigurationProvider _dataStores;

    /// <summary>Initializes a new instance of the <see cref="UpdateDataSetEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSetProvider">Reads and writes the data set.</param>
    /// <param name="categories">Reads the category tree a category name is resolved in.</param>
    /// <param name="dataStores">Reads the data stores the sources name, from which the data set's kind is worked out (FDW-6806).</param>
    protected UpdateDataSetEndpointBase(
        ILogger<UpdateDataSetEndpointBase> logger,
        IDataSetConfigurationProvider dataSetProvider,
        ICategoryConfigurationProvider categories,
        IDataStoreConfigurationProvider dataStores) : base(logger)
    {
        _dataSetProvider = dataSetProvider;
        _categories = categories;
        _dataStores = dataStores;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "datasets";

    /// <summary>Returns the data set name from the update request.</summary>
    protected override string GetResourceIdentifier(UpdateDataSetRequest request) => request.Name;

    /// <summary>Finds the existing data set configuration to update.</summary>
    protected override Task<Result<DataSetDetailResponse?>> FindForUpdate(UpdateDataSetRequest request, CancellationToken ct)
    {
        return LoadDataSetDetail(request.Name, ct);
    }

    /// <summary>Updates the data set configuration and persists it.</summary>
    protected override Task<Result<DataSetDetailResponse>> Update(
        UpdateDataSetRequest request,
        DataSetDetailResponse existing,
        CancellationToken ct)
    {
        return SaveUpdatedDataSet(request, ct);
    }

    /// <summary>
    /// Loads a data set by name and returns as detail DTO.
    /// Override for custom behavior.
    /// </summary>
    protected virtual async Task<Result<DataSetDetailResponse?>> LoadDataSetDetail(string name, CancellationToken ct)
    {
        DataSetEndpointLog<CrudUpdateEndpointBase<UpdateDataSetRequest, DataSetDetailResponse>>.LoadingDataSet(Logger, name, string.Empty);

        var result = await _dataSetProvider.Get(name, ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue)) return result.PassUp<DataSetDetailResponse?>();

        if (resultValue is null)
        {
            DataSetEndpointLog<CrudUpdateEndpointBase<UpdateDataSetRequest, DataSetDetailResponse>>.DataSetNotFound(Logger, name);
            return Result<DataSetDetailResponse?>.NoValue();
        }

        return await Detail(resultValue, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Loads the current configuration, merges the updates, and saves.
    /// Override for custom behavior.
    /// </summary>
    [ApprovedFallback("an update that omits a field keeps the stored value")]
    protected virtual async Task<Result<DataSetDetailResponse>> SaveUpdatedDataSet(UpdateDataSetRequest request, CancellationToken ct)
    {
        DataSetEndpointLog<CrudUpdateEndpointBase<UpdateDataSetRequest, DataSetDetailResponse>>.UpdatingDataSet(Logger, request.Name);

        var loadResult = await _dataSetProvider.Get(request.Name, ct).ConfigureAwait(false);
        if (!loadResult.HasSucceeded(out var load)) return loadResult.PassUp<DataSetDetailResponse>();

        if (load is null)
            return Failure.From(DataSetEndpointLog<CrudUpdateEndpointBase<UpdateDataSetRequest, DataSetDetailResponse>>.DataSetNotFound(Logger, request.Name));

        var existing = load;
        // Read before the merge changes the fields: an update that leaves the key marks and keys alone is not judged on them.
        var marked = DataSetKeys.Marked(existing);

        var childrenValidation = ValidateRequestedChildren(request);
        if (!childrenValidation.HasSucceeded(out _)) return childrenValidation.PassUp<DataSetDetailResponse>();

        // An absolute address in a source's path, container name or endpoint would replace its connection's own address (FDW-9244).
        var addressed = await StatedAddressGate.AdmitSources(
            _dataStores, Resolve<IConnectionConfigurationProvider>, request.Sources ?? [], Resolve<IOutboundAddressPolicy>, Logger, ct).ConfigureAwait(false);
        if (addressed.IsFailure || addressed.IsCancelled) return addressed.PassUp<DataSetDetailResponse>();

        var category = await RequestedCategory(request, existing, ct).ConfigureAwait(false);
        if (!category.HasSucceeded(out var categoryValue)) return category.PassUp<DataSetDetailResponse>();

        // An owner the request states is judged against the one stored, before anything else is merged; one it leaves out keeps the stored (FDW-8785).
        var owner = await DataSetOwnerRequests.ApplyToUpdate(request.Owner, existing, HttpContext, Logger, ct).ConfigureAwait(false);
        if (owner.IsFailure || owner.IsCancelled) return owner.PassUp<DataSetDetailResponse>();

        // Merge updates
        ApplyRequestedValues(existing, request);
        existing.CategoryId = categoryValue;
        existing.Version = request.Version ?? existing.Version;
        existing.RecordTypeName = request.RecordTypeName ?? existing.RecordTypeName;
        var storedSources = existing.Sources.ToList();
        var children = ApplyRequestedChildren(existing, request, new DataSetRequestValues(request.Name, Logger));
        if (!children.IsSuccess) return children.PassUp<DataSetDetailResponse>();

        // The kind follows the merged sources (FDW-6806): a data set whose sources now make another kind moves to it, carrying everything.
        var kinded = await Kinded(existing, storedSources, request, ct).ConfigureAwait(false);
        if (!kinded.HasSucceeded(out var kindedValue)) return kinded.PassUp<DataSetDetailResponse>();

        var updated = kindedValue!;

        // Checked over the merged set, so a source whose mappings the request leaves out is checked with its stored ones (FDW-5022).
        if (DataSetQueryHelper.ValidateSaved(updated, Logger) is { IsSuccess: false } refused)
            return refused.PassUp<DataSetDetailResponse>();

        return await SaveMerged(updated, request, marked, ct).ConfigureAwait(false);
    }

    // Saves the merged data set and answers with its detail. Its keys are judged when the request states keys or changes a key mark.
    private async Task<Result<DataSetDetailResponse>> SaveMerged(
        IDataSetImplementationConfiguration updated, UpdateDataSetRequest request, IEnumerable<string> marked, CancellationToken ct)
    {
        DataSetKeys.OrderByFields(updated);
        if ((request.KeyFields is not null || !marked.SequenceEqual(DataSetKeys.Marked(updated), StringComparer.Ordinal))
            && DataSetKeys.Validate(updated, Logger) is { IsSuccess: false } mismatched)
            return mismatched.PassUp<DataSetDetailResponse>();

        var name = request.Name;
        var saveResult = await _dataSetProvider.Update(updated, "DataSet", updated.Implementation, updated.Name, ct).ConfigureAwait(false);
        if (!saveResult.IsSuccess)
        {
            DataSetEndpointLog<CrudUpdateEndpointBase<UpdateDataSetRequest, DataSetDetailResponse>>.DataSetUpdateFailed(Logger, name, "Save failed");
            return saveResult.PassUp<DataSetDetailResponse>();
        }

        DataSetEndpointLog<CrudUpdateEndpointBase<UpdateDataSetRequest, DataSetDetailResponse>>.DataSetUpdated(Logger, name);
        var detail = await Detail(updated, ct).ConfigureAwait(false);
        return !detail.HasSucceeded(out var detailValue) || detailValue is null ? detail.PassUp<DataSetDetailResponse>() : Result<DataSetDetailResponse>.Succeeded(detailValue);
    }

    // The merged data set as the kind its sources make (FDW-6806): the same configuration when the kind is unchanged, else the configuration of
    // the new kind carrying everything (DataSetKindMove). Refused for a Graph data set or a Variation, whose kind its sources do not make
    // (ImplementationChangeNotAllowed), for a value the request states that the kind has no place for, and, in one answer, for everything
    // the request leaves behind that the data set cannot keep (DataSetLeftoverRules, FDW-6807).
    [ApprovedFallback("an update that omits a field keeps the stored value")]
    private async Task<Result<IDataSetImplementationConfiguration>> Kinded(
        IDataSetImplementationConfiguration existing, IReadOnlyCollection<DataSetSourceConfiguration> storedSources,
        UpdateDataSetRequest request, CancellationToken ct)
    {
        var kind = await DataSetKindDerivation.Derive(
            request.Name, [.. existing.Sources.Select(source => (source.SourceName, (string?)source.DataStoreName, (string?)source.SourceKind))], _dataStores, Logger, ct)
            .ConfigureAwait(false);
        if (!kind.HasSucceeded(out var kindValue)) return kind.PassUp<IDataSetImplementationConfiguration>();

        // A Graph data set and a Variation have no sources to make their kind, so the kind the sources make is never theirs: this route would move one to Simple and drop
        // what Simple has no place for. They are updated by their own routes (FDW-6129).
        if (!DataSetKindDerivation.FollowsItsSources(existing.Implementation))
            return Failure.From(DataSetsResultCodes.ImplementationChangeNotAllowed, Logger, ResultDetails.Create("name", request.Name, "implementation", existing.Implementation, "requested", kindValue!));

        var parts = DataSetQueryHelper.ValidateKindParts(
            kindValue!, request.Joins is { Count: > 0 }, request.Aggregates is { Count: > 0 }, request.SourceCombination,
            request.FederationOptions is { Count: > 0 }, request.Name, Logger);
        if (!parts.HasSucceeded(out _)) return parts.PassUp<IDataSetImplementationConfiguration>();

        var mergedFederationStrategy = request.FederationStrategy ?? existing.FederationStrategyOrNone();
        // A kind with no strategy refuses one the request states here; a stored one the request does not remove is left behind.
        var strategy = DataSetQueryHelper.ValidateFederationStrategy(
            kindValue!,
            string.Equals(kindValue, FederatedDataSetConfiguration.ImplementationName, StringComparison.Ordinal)
                ? mergedFederationStrategy
                : request.FederationStrategy,
            request.Name, Logger);
        return !strategy.HasSucceeded(out _)
            ? strategy.PassUp<IDataSetImplementationConfiguration>()
            : Moved(existing, storedSources, kindValue!, request, mergedFederationStrategy);
    }

    // The request's parts go on the stored data set before the move, so what the request removes is not left behind, and on the moved one after
    // it, which has the parts the stored kind had no place for.
    private Result<IDataSetImplementationConfiguration> Moved(
        IDataSetImplementationConfiguration existing, IReadOnlyCollection<DataSetSourceConfiguration> storedSources, string kind,
        UpdateDataSetRequest request, string? federationStrategy)
    {
        var values = new DataSetRequestValues(request.Name, Logger);
        var applied = ApplyKindParts(existing, request, federationStrategy, values);
        if (!applied.IsSuccess) return applied.PassUp<IDataSetImplementationConfiguration>();

        if (DataSetLeftoverRules.Validate(storedSources, existing, kind, Logger) is { IsSuccess: false } left)
            return left.PassUp<IDataSetImplementationConfiguration>();

        if (string.Equals(kind, existing.Implementation, StringComparison.Ordinal))
            return Result<IDataSetImplementationConfiguration>.Succeeded(existing);

        var moved = DataSetKindMove.To(existing, kind, Logger);
        if (!moved.HasSucceeded(out var movedValue)) return moved;

        var reapplied = ApplyKindParts(movedValue!, request, federationStrategy, values);
        return reapplied.IsSuccess ? moved : reapplied.PassUp<IDataSetImplementationConfiguration>();
    }

    // The parts only some kinds have, on a data set whose kind has them: a Simple one's aggregates, a joined one's joins and statement of how
    // the sources combine (FDW-6946), each replacing the stored ones when sent, and a Federated one's merged federation strategy and its option
    // values. A blank strategy removes the stated one, so the configured default applies.
    private static Result ApplyKindParts(
        IDataSetImplementationConfiguration dataSet, UpdateDataSetRequest request, string? federationStrategy, DataSetRequestValues values)
    {
        if (request.Aggregates is not null && dataSet is ISimpleDataSetConfiguration simple)
        {
            var aggregates = DataSetQueryHelper.MapAggregates(request.Aggregates, values);
            if (!aggregates.HasSucceeded(out var aggregatesValue)) return aggregates.PassUp();
            simple.Aggregates = aggregatesValue!;
        }

        if (dataSet is not IJoinedDataSetConfiguration joined)
            return Result.Succeeded();

        if (request.Joins is not null)
            joined.Joins = DataSetQueryHelper.MapJoins(request.Joins);

        if (request.SourceCombination is { } combination)
            joined.SourceCombination = combination;

        if (dataSet is IFederatedDataSetConfiguration federated)
        {
            federated.FederationStrategy = string.IsNullOrWhiteSpace(federationStrategy) ? null : federationStrategy;
            if (request.FederationOptions is not null)
                federated.FederationOptions = DataSetQueryHelper.MapFederationOptions(request.FederationOptions);
        }

        return Result.Succeeded();
    }

    // A category left out leaves the stored one; an empty name takes the data set out of its category; a name must be a category of the
    // DataSet type.
    private async Task<Result<Guid?>> RequestedCategory(
        UpdateDataSetRequest request, IDataSetImplementationConfiguration existing, CancellationToken ct)
    {
        if (request.Category is null) return (existing.CategoryId) is { } found ? Result<Guid?>.Succeeded(found) : Result<Guid?>.NoValue();

        var tree = await DataSetCategoryLinks.Tree(_categories, Logger, ct).ConfigureAwait(false);
        return !tree.HasSucceeded(out var treeValue) || treeValue is null
            ? tree.PassUp<Guid?>()
            : DataSetCategoryLinks.Resolve(treeValue, request.Category, Logger);
    }

    // The data set as the API answers it: its category by name and path.
    private async Task<Result<DataSetDetailResponse?>> Detail(IDataSetImplementationConfiguration dataSet, CancellationToken ct)
    {
        var tree = await DataSetCategoryLinks.Tree(_categories, Logger, ct).ConfigureAwait(false);
        if (!tree.HasSucceeded(out var treeValue) || treeValue is null) return tree.PassUp<DataSetDetailResponse?>();

        var described = DataSetCategoryLinks.Describe(DataSetQueryHelper.MapToDetail(dataSet), treeValue, dataSet.CategoryId, Logger);
        return !described.HasSucceeded(out var describedValue)
            ? described.PassUp<DataSetDetailResponse?>()
            : describedValue is null ? Result<DataSetDetailResponse?>.NoValue() : Result<DataSetDetailResponse?>.Succeeded(describedValue);
    }

    // The child lists the request carries, each validated only when present (a null list leaves
    // the stored one alone). The first failure is the answer.
    private Result<bool> ValidateRequestedChildren(UpdateDataSetRequest request)
    {
        // The display name, before anything is written (FDW-6117).
        var displayNameChecked = DataSetNames.Check(request.DisplayName, request.Abbreviation, request.Name, Logger);
        if (!displayNameChecked.HasSucceeded(out _)) return displayNameChecked;

        // The data set's classification when the PATCH names one and, when fields are replaced, each field's.
        IEnumerable<int> fieldClassifications = request.Fields is null ? [] : request.Fields.Select(f => f.ClassificationId).OfType<int>();
        var classified = DataClassificationValidator.Validate(
            request.ClassificationId is { } named ? fieldClassifications.Prepend(named) : fieldClassifications, Logger);
        if (!classified.IsSuccess) return classified.PassUp<bool>();

        // Each replaced field's datum type and data type, when fields are replaced.
        var typed = DataSetQueryHelper.ValidateFieldTypes(request.Fields, Logger);
        if (!typed.IsSuccess) return typed.PassUp<bool>();

        if (request.Aggregates is not null)
        {
            var aggregates = DataSetQueryHelper.ValidateAggregates(request.Aggregates, request.Name, Logger);
            if (!aggregates.HasSucceeded(out _)) return aggregates;
        }

        if (request.Filters is not null)
        {
            var filters = DataSetQueryHelper.ValidateFilters(request.Filters, request.Name, Logger);
            if (!filters.HasSucceeded(out _)) return filters;
        }

        return request.Sources is null
            ? Result<bool>.Succeeded(true)
            : DataSetQueryHelper.ValidateFieldMappings(request.Sources, request.Name, Logger);
    }

    // Sets each value the request sends; a field the request does not send is not touched.
    private static void ApplyRequestedValues(IDataSetImplementationConfiguration existing, UpdateDataSetRequest request)
    {
        DataSetNames.Set(existing, request.DisplayName, request.Abbreviation);

        if (request.Description is { } description)
        {
            existing.Description = description;
        }

        if (request.ClassificationId is { } classificationId)
        {
            existing.ClassificationId = classificationId;
        }

        if (request.SourceDataSetName is { } sourceDataSetName)
        {
            existing.SourceDataSetName = sourceDataSetName;
        }
    }

    private static Result ApplyRequestedChildren(
        IDataSetImplementationConfiguration existing, UpdateDataSetRequest request, DataSetRequestValues values)
    {
            var replaced = ReplaceFieldsAndSources(existing, request, values);
            if (!replaced.IsSuccess) return replaced;

            if (request.KeyFields is not null)
            {
                var keys = DataSetQueryHelper.MapKeyFields(request.KeyFields, existing.KeyFields, values);
                if (!keys.HasSucceeded(out var keysValue)) return keys.PassUp();
                existing.KeyFields = keysValue!;
            }

            if (request.Filters is not null)
            {
                existing.Filters = DataSetQueryHelper.MapFilters(request.Filters);
            }

            if (request.Caching is not null)
            {
                var caching = DataSetQueryHelper.MapCaching(
                    DataSetQueryHelper.CachingToStore(request.Caching, existing.Caching), existing.Implementation, values);
                if (!caching.HasSucceeded(out var cachingValue)) return caching.PassUp();
                existing.Caching = cachingValue;
            }

            return Result.Succeeded();
    }

    // The fields and sources the request replaces. One the data set already has keeps what the request does not state; a new one must
    // state the values its caller chooses, or the update is refused (FDW-3931).
    private static Result ReplaceFieldsAndSources(
        IDataSetImplementationConfiguration existing, UpdateDataSetRequest request, DataSetRequestValues values)
    {
        if (request.Fields is not null)
        {
            var fields = DataSetQueryHelper.MapFields(request.Fields, existing.Fields, values);
            if (!fields.HasSucceeded(out var fieldsValue)) return fields.PassUp();
            existing.Fields = fieldsValue!;
        }

        if (request.Sources is not null)
        {
            var sources = DataSetQueryHelper.MapSources(request.Sources, existing.Sources, values);
            if (!sources.HasSucceeded(out var sourcesValue)) return sources.PassUp();
            existing.Sources = sourcesValue!;
        }

        return Result.Succeeded();
    }

}
