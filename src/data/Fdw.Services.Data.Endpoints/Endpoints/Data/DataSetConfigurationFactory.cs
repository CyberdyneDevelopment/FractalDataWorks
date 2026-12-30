using System;
using System.Linq;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Builds the configuration of the kind the create request's sources make (FDW-6806, <see cref="DataSetKindDerivation"/>): each kind of data
/// set is its own implementation with its own configuration class and table (FDW-1031).
/// </summary>
/// <remarks>
/// A Simple data set takes the request's aggregates, a Compound one its joins, a Federated one its joins and its
/// federation strategy. A kind with an option in <c>DataSetTypes</c> but no implementation here (one declared
/// outside FDW) is refused as an invalid implementation rather than given another kind's configuration.
/// </remarks>
internal static class DataSetConfigurationFactory
{
    /// <summary>Builds the configuration a create request describes.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="request">The create request.</param>
    /// <param name="kind">The kind the request's sources make, worked out by <see cref="DataSetKindDerivation"/>.</param>
    /// <param name="categoryId">The identity of the category the request names; null when it names none.</param>
    /// <param name="owner">Who owns the new data set: the calling user unless the request states another owner, which the caller has checked (FDW-4346, FDW-8785).</param>
    /// <param name="values">Refuses a value the caller must choose and leaves out (FDW-3931).</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// The configuration, <c>ImplementationInvalid</c> when the kind has no implementation here, the refusal naming a setting a value the
    /// request must state and leaves out (<c>ValueRequired</c>), or a refusal of its parts from <see cref="DataSetQueryHelper.ValidateSaved"/>.
    /// </returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<IDataSetImplementationConfiguration> Create<TOwner>(
        CreateDataSetRequest request, string kind, Guid? categoryId, DataSetOwner owner, DataSetRequestValues values, ILogger<TOwner> logger)
    {
        // The display name, before anything is built or written (FDW-6117).
        var named = DataSetNames.Check(request.DisplayName, request.Abbreviation, request.Name, logger);
        if (!named.HasSucceeded(out _)) return named.PassUp<IDataSetImplementationConfiguration>();

        // A version the request leaves out is the kind's declared one (FDW-3956).
        var version = values.DeclaredText(request.Version, kind, DataSetDeclaredDefaults.Version, "version");
        if (!version.HasSucceeded(out var versionValue)) return version.PassUp<IDataSetImplementationConfiguration>();

        var caching = DataSetQueryHelper.MapCaching(request.Caching, kind, values);
        if (!caching.HasSucceeded(out var cachingValue)) return caching.PassUp<IDataSetImplementationConfiguration>();

        // Nothing exists yet on create, so no source or field has a stored value to keep.
        var fields = DataSetQueryHelper.MapFields(request.Fields, [], values);
        if (!fields.HasSucceeded(out var fieldsValue)) return fields.PassUp<IDataSetImplementationConfiguration>();

        var sources = DataSetQueryHelper.MapSources(request.Sources, [], values);
        if (!sources.HasSucceeded(out var sourcesValue)) return sources.PassUp<IDataSetImplementationConfiguration>();

        var aggregates = DataSetQueryHelper.MapAggregates(request.Aggregates, values);
        if (!aggregates.HasSucceeded(out var aggregatesValue)) return aggregates.PassUp<IDataSetImplementationConfiguration>();

        var keys = DataSetQueryHelper.MapKeyFields(request.KeyFields, [], values);
        if (!keys.HasSucceeded(out var keysValue)) return keys.PassUp<IDataSetImplementationConfiguration>();

        IOwnedDataSetConfiguration config;
        if (string.Equals(kind, SimpleDataSetConfiguration.ImplementationName, StringComparison.Ordinal))
            config = new SimpleDataSetConfiguration { Aggregates = aggregatesValue! };
        else if (string.Equals(kind, CompoundDataSetConfiguration.ImplementationName, StringComparison.Ordinal))
            config = new CompoundDataSetConfiguration
            {
                Joins = DataSetQueryHelper.MapJoins(request.Joins),
                SourceCombination = request.SourceCombination,
            };
        else if (string.Equals(kind, FederatedDataSetConfiguration.ImplementationName, StringComparison.Ordinal))
            config = new FederatedDataSetConfiguration
            {
                Joins = DataSetQueryHelper.MapJoins(request.Joins),
                FederationStrategy = request.FederationStrategy,
                SourceCombination = request.SourceCombination,
                FederationOptions = DataSetQueryHelper.MapFederationOptions(request.FederationOptions),
            };
        else
            return Failure.From(DataSetsResultCodes.ImplementationInvalid, logger, ImplementationInvalidCode.Describe(request.Name, kind));

        config.Name = request.Name;
        config.Implementation = kind;
        config.Description = request.Description ?? string.Empty;
        DataSetNames.Set(config, request.DisplayName, request.Abbreviation);
        config.ClassificationId = request.ClassificationId;
        config.CategoryId = categoryId;
        DataSetOwners.Set(config, owner);
        config.Version = versionValue!;
        config.RecordTypeName = request.RecordTypeName;
        config.KeyFields = keysValue!;
        config.SourceDataSetName = request.SourceDataSetName;
        config.Fields = fieldsValue!;
        config.Sources = sourcesValue!;
        config.Caching = cachingValue;
        config.Filters = DataSetQueryHelper.MapFilters(request.Filters);

        // Joins name the data set's own sources, and a Compound data set's mappings name every column it reads (FDW-5022).
        if (DataSetQueryHelper.ValidateSaved(config, logger) is { IsSuccess: false } refused)
            return refused.PassUp<IDataSetImplementationConfiguration>();

        DataSetKeys.OrderByFields(config);
        if (DataSetKeys.Validate(config, logger) is { IsSuccess: false } mismatched)
            return mismatched.PassUp<IDataSetImplementationConfiguration>();

        return Result<IDataSetImplementationConfiguration>.Succeeded(config);
    }
}
