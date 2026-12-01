using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// Carries a data set from the configuration of its stored kind to the configuration of another (FDW-6806): the one move between kinds, which
/// an update whose sources change the kind and the conversion to a Graph data set (FDW-6972) both use, never a second copy.
/// </summary>
/// <remarks>
/// Everything a data set is keeps its identity: the domain Id and name (so references by either still resolve), the fields with their Ids
/// (so their descriptions and notes follow), the sources with their mappings and transformation chains keyed by mapping Id, the key fields,
/// filters, caching, category, classification, owner, version and audit trail. A part the target kind has no place for is refused,
/// never dropped (<see cref="DataSetLeftoverRules"/>, FDW-6807). The provider's write of the moved record retires the old kind's row in the
/// same unit (DomainConfigurationProviderBase), so nothing is half moved.
/// </remarks>
public static class DataSetKindMove
{
    /// <summary>Builds the configuration of <paramref name="kind"/> that carries everything <paramref name="stored"/> carries.</summary>
    /// <param name="stored">The data set as it is stored, with the request's changes already merged.</param>
    /// <param name="kind">The kind the data set moves to: Simple, Compound or Federated.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// The moved configuration, or the refusal: <c>PartsLeftBehind</c> listing everything the kind has no place for, or
    /// <c>ImplementationInvalid</c> for a kind with no configuration here.
    /// </returns>
    public static IGenericResult<IDataSetImplementationConfiguration> To(IDataSetImplementationConfiguration stored, string kind, ILogger logger)
    {
        // Every source is carried, so the rule judges only what the kind has no place for.
        if (DataSetLeftoverRules.Validate([.. stored.Sources], stored, kind, logger) is { IsFailure: true } refused)
            return refused.ToNewResult<IDataSetImplementationConfiguration>();

        if (string.Equals(kind, SimpleDataSetConfiguration.ImplementationName, StringComparison.Ordinal))
            return Carried(stored, new SimpleDataSetConfiguration { Aggregates = [.. stored.AggregatesOrNone()] }, kind);

        if (string.Equals(kind, CompoundDataSetConfiguration.ImplementationName, StringComparison.Ordinal))
        {
            return Carried(
                stored,
                new CompoundDataSetConfiguration { Joins = [.. stored.JoinsOrNone()], SourceCombination = stored.SourceCombinationOrNone() },
                kind);
        }

        if (string.Equals(kind, FederatedDataSetConfiguration.ImplementationName, StringComparison.Ordinal))
        {
            return Carried(
                stored,
                new FederatedDataSetConfiguration
                {
                    Joins = [.. stored.JoinsOrNone()],
                    SourceCombination = stored.SourceCombinationOrNone(),
                    FederationStrategy = stored.FederationStrategyOrNone(),
                    FederationOptions = [.. stored.FederationOptionsOrNone()],
                },
                kind);
        }

        return GenericResult<IDataSetImplementationConfiguration>.Failure(
            DataSetsResultCodes.ImplementationInvalid, logger, ImplementationInvalidCode.Describe(stored.Name, kind));
    }

    // Every member a data set of any kind carries, onto the target; the conversion to a Graph data set (FDW-6972) carries it the same way.
    internal static IGenericResult<IDataSetImplementationConfiguration> Carried(
        IDataSetImplementationConfiguration stored, IDataSetImplementationConfiguration target, string kind)
    {
        target.Id = stored.Id;
        target.Name = stored.Name;
        target.Domain = stored.Domain;
        target.Implementation = kind;
        target.DisplayName = stored.DisplayName;
        target.Abbreviation = stored.Abbreviation;
        target.IsSortable = stored.IsSortable;
        target.IsFilterable = stored.IsFilterable;
        target.SourceDataSetName = stored.SourceDataSetName;
        target.Description = stored.Description;
        target.ClassificationId = stored.ClassificationId;
        target.OwnerUserId = stored.OwnerUserId;
        target.Version = stored.Version;
        target.CategoryId = stored.CategoryId;
        target.RecordTypeName = stored.RecordTypeName;
        target.Fields = stored.Fields;
        target.Sources = stored.Sources;
        target.KeyFields = stored.KeyFields;
        target.Filters = stored.Filters;
        target.Caching = stored.Caching;
        target.IsCurrent = stored.IsCurrent;
        target.IsDeleted = stored.IsDeleted;
        target.SrcCreateDate = stored.SrcCreateDate;
        target.CreateDate = stored.CreateDate;
        target.CreateBy = stored.CreateBy;
        target.CreateOnBehalfOf = stored.CreateOnBehalfOf;
        target.ModifyDate = stored.ModifyDate;
        target.ModifyBy = stored.ModifyBy;
        target.ModifyOnBehalfOf = stored.ModifyOnBehalfOf;
        return GenericResult<IDataSetImplementationConfiguration>.Success(target);
    }
}
