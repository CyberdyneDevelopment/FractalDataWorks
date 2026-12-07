using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Calculations.Aggregations;
using Fdw.Commands.Data.Abstractions;
using Fdw.Conventions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Fdw.Services.Data.Clients.Models;
// Alias, not a namespace import: this is the only Fdw.Data.DataSets type this file needs, and that
// namespace also holds the pipeline JoinConfiguration, which has nothing to do with dataset joins.
using DataSetFieldMappingConfiguration = Fdw.Data.DataSets.DataSetFieldMappingConfiguration;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Internal helper for building common QueryCommand filters and DTO mapping functions
/// used by DataSet endpoint base classes.
/// </summary>
internal static class DataSetQueryHelper
{
    private static readonly IFilterOperator EqualOperator = FilterOperators.ByName("Equal")
        ?? throw new InvalidOperationException("FilterOperators.Equal not found");

    /// <summary>Builds filter for active rows (IsCurrent=true AND IsDeleted=false).</summary>
    internal static FilterExpression ActiveFilterFor(string propertyName, object value) => new()
    {
        Root = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = nameof(IDataSetImplementationConfiguration.IsCurrent), Operator = EqualOperator, Value = true },
                new FilterCondition { PropertyName = nameof(IDataSetImplementationConfiguration.IsDeleted), Operator = EqualOperator, Value = false },
                new FilterCondition { PropertyName = propertyName, Operator = EqualOperator, Value = value }
            ]
        }
    };

    internal static FilterExpression ActiveFilter() => new()
    {
        Root = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = nameof(IDataSetImplementationConfiguration.IsCurrent), Operator = EqualOperator, Value = true },
                new FilterCondition { PropertyName = nameof(IDataSetImplementationConfiguration.IsDeleted), Operator = EqualOperator, Value = false }
            ]
        }
    };

    /// <summary>Builds filter for a specific dataset by name + active.</summary>
    internal static FilterExpression ByNameFilter(string name) => new()
    {
        Root = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = nameof(IDataSetImplementationConfiguration.Name), Operator = EqualOperator, Value = name },
                new FilterCondition { PropertyName = nameof(IDataSetImplementationConfiguration.IsCurrent), Operator = EqualOperator, Value = true },
                new FilterCondition { PropertyName = nameof(IDataSetImplementationConfiguration.IsDeleted), Operator = EqualOperator, Value = false }
            ]
        }
    };

    /// <summary>Builds filter for child records by parent FK + active.</summary>
    internal static FilterExpression ByParentIdFilter(string fkPropertyName, Guid domainConfigurationId) => new()
    {
        Root = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes =
            [
                new FilterCondition { PropertyName = fkPropertyName, Operator = EqualOperator, Value = domainConfigurationId },
                new FilterCondition { PropertyName = "IsCurrent", Operator = EqualOperator, Value = true },
                new FilterCondition { PropertyName = "IsDeleted", Operator = EqualOperator, Value = false }
            ]
        }
    };

    /// <summary>Maps what a name resolved to: the data set's detail, under the name and id of the variation when the name is one (FDW-2390).</summary>
    /// <param name="resolved">What the name names.</param>
    /// <returns>The detail, marked with its kind and the name of what it varies directly.</returns>
    internal static DataSetDetailResponse MapToDetail(ResolvedDataSet resolved)
    {
        var detail = MapToDetail(resolved.DataSet);
        detail.Id = resolved.Id;
        detail.Name = resolved.Name;
        detail.Kind = resolved.Kind;
        detail.ParentName = resolved.ParentName;
        if (resolved.Variation is { } view)
        {
            detail.DisplayName = view.DisplayName;
            detail.Description = view.Description;
            detail.ClassificationId = view.ClassificationId;
            // The detail is the base data set's, under the view's name: the owner it shows is the view's.
            detail.OwnerUserId = view.OwnerUserId;
            detail.Owner = OwnerPayload(view);
            Describe(detail, view);
        }

        return detail;
    }

    // Who owns the data set as the answers state it (FDW-8784): the stored pair of a Simple, Compound, Federated or Graph data set, a variation's own columns in the same shape; null when it has no owner.
    private static DataSetOwnerPayload? OwnerPayload(IDataSetImplementationConfiguration config)
        => config.OwnerOrNone() is { } owner ? new DataSetOwnerPayload { Kind = owner.Kind, Id = owner.Id } : null;

    // What only a variation has: the kind, what it varies, who owns it and its stored filter. A data set of another kind has none of it.
    private static void Describe(DataSetDetailResponse detail, IDataSetVariationImplementationConfiguration variation)
    {
        detail.VariationKind = variation.VariationKind;
        detail.BaseDataSetId = variation.BaseDataSetId;
        detail.ParentVariationId = variation.ParentVariationId;
        detail.OwnerWorkspaceId = variation.OwnerWorkspaceId;
        detail.VariationFilters = variation.StoredFilters;
    }

    private static void Describe(DataSetSummaryResponse summary, IDataSetVariationImplementationConfiguration variation)
    {
        summary.VariationKind = variation.VariationKind;
        summary.BaseDataSetId = variation.BaseDataSetId;
        summary.ParentVariationId = variation.ParentVariationId;
        summary.OwnerWorkspaceId = variation.OwnerWorkspaceId;
        summary.VariationFilters = variation.StoredFilters;
    }

    internal static DataSetDetailResponse MapToDetail(IDataSetImplementationConfiguration config)
    {
        var detail = DetailOf(config);
        if (config is IDataSetVariationImplementationConfiguration variation)
            Describe(detail, variation);

        return detail;
    }

    private static DataSetDetailResponse DetailOf(IDataSetImplementationConfiguration config) => new()
    {
        Id = config.Id,
        Name = config.Name,
        DisplayName = config.DisplayName,
        Abbreviation = config.Abbreviation,
        Description = config.Description,
        ClassificationId = config.ClassificationId,
        OwnerUserId = config.OwnerUserId,
        Owner = OwnerPayload(config),
        OwnerWorkspaceId = config.WorkspaceOwnerOrNone(),
        Version = config.Version,
        Implementation = config.Implementation,
        FederationStrategy = config.FederationStrategyOrNone(),
        SourceCombination = config.SourceCombinationOrNone(),
        FederationOptions = config is IFederatedDataSetConfiguration { } withOptions
            ? [.. withOptions.FederationOptions.Where(o => o.IsCurrent && !o.IsDeleted).Select(o => new DataSetFederationOptionPayload { Name = o.OptionName, Value = o.OptionValue })]
            : [],
        SourceDataSetName = config.SourceDataSetName,
        RecordTypeName = config.RecordTypeName,
        Fields = config.Fields
            .OrderBy(f => f.Ordinal)
            .Select(f => MapToFieldDto(config.Id, f))
            .ToList(),
        Sources = config.Sources
            .OrderBy(s => s.Priority)
            .Select(MapToSourceDto)
            .ToList(),
        Aggregates = config.AggregatesOrNone()
            .OrderBy(a => a.Ordinal)
            .Select(MapToAggregateDto)
            .ToList(),
        KeyFields = [.. config.KeyFields.OrderBy(k => k.Ordinal).Select(k => new DataSetKeyFieldPayload { KeyName = k.KeyName, KeyType = k.KeyType })],
        SurrogateKeyFields = config.KeyFields
            .Where(k => string.Equals(k.KeyType, "Surrogate", StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k.Ordinal)
            .Select(k => k.KeyName)
            .ToList(),
        NaturalKeyFields = config.KeyFields
            .Where(k => string.Equals(k.KeyType, "Natural", StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k.Ordinal)
            .Select(k => k.KeyName)
            .ToList(),
        Filters = config.Filters
            .Where(f => f.IsCurrent && !f.IsDeleted)
            .OrderBy(f => f.Ordinal)
            .Select(f => new DataSetFilterConditionPayload
            {
                FieldName = f.FieldName,
                Operator = f.Operator,
                Value = f.Value,
                DataType = f.DataType
            })
            .ToList(),
        Joins = config.JoinsOrNone()
            .OrderBy(j => j.Ordinal)
            .Select(j => new DataSetJoinPayload
            {
                LeftSource = j.LeftSourceName,
                RightSource = j.RightSourceName,
                JoinType = j.JoinType,
                Columns = [.. j.OrderedColumns().Select(c => new DataSetJoinColumnPayload { LeftField = c.LeftFieldName, RightField = c.RightFieldName })]
            })
            .ToList(),
        Caching = config.Caching is null
            ? null
            : new DataSetCachingPayload
            {
                Enabled = config.Caching.Enabled,
                DurationMinutes = config.Caching.DurationMinutes,
                KeyPattern = config.Caching.KeyPattern
            },
        CreatedAt = config.CreateDate,
        ModifiedAt = config.ModifyDate,
        CreatedBy = config.CreateBy,
        ModifiedBy = config.ModifyBy,
        CreatedOnBehalfOf = config.CreateOnBehalfOf,
        ModifiedOnBehalfOf = config.ModifyOnBehalfOf
    };

    internal static DataSetSummaryResponse MapToSummary(IDataSetImplementationConfiguration config)
    {
        var summary = SummaryOf(config);
        if (config is IDataSetVariationImplementationConfiguration variation)
            Describe(summary, variation);

        return summary;
    }

    private static DataSetSummaryResponse SummaryOf(IDataSetImplementationConfiguration config) => new()
    {
        Id = config.Id,
        Implementation = config.Implementation,
        Name = config.Name,
        DisplayName = config.DisplayName,
        Abbreviation = config.Abbreviation,
        Description = config.Description,
        ClassificationId = config.ClassificationId,
        OwnerUserId = config.OwnerUserId,
        Owner = OwnerPayload(config),
        OwnerWorkspaceId = config.WorkspaceOwnerOrNone(),
        Version = config.Version,
        CreatedAt = config.CreateDate,
        ModifiedAt = config.ModifyDate,
        CreatedBy = config.CreateBy,
        ModifiedBy = config.ModifyBy,
        CreatedOnBehalfOf = config.CreateOnBehalfOf,
        ModifiedOnBehalfOf = config.ModifyOnBehalfOf
    };

    // The field row carries no data set id: it hangs from its data set by RowId. The caller names the
    // data set it read the field from, and the data set's Id is the domain Id its implementation carries.
    internal static DataSetFieldPayload MapToFieldDto(Guid dataSetId, DataSetFieldConfiguration field) => new()
    {
        Id = field.Id,
        DataSetId = dataSetId,
        Name = field.Name,
        DataType = field.TypeName,
        TypeName = field.TypeName,
        IsNullable = field.IsNullable,
        IsRequired = field.IsRequired,
        IsKey = field.IsKey,
        IsIndexed = field.IsIndexed,
        IsFilterable = field.IsFilterable,
        FilterOperators = [.. DataSetFieldFilters.Operators(field)],
        MaxLength = field.MaxLength,
        DefaultValue = field.DefaultValue,
        Ordinal = field.Ordinal,
        Description = field.Description,
        ClassificationId = field.ClassificationId,
        DatumTypeId = field.DatumTypeId,
        Role = field.Role,
        IsJoinKey = field.IsJoinKey,
        CalculationName = field.CalculationName,
        IsCalculated = field.IsCalculated
    };

    internal static DataSetSourcePayload MapToSourceDto(DataSetSourceConfiguration source) => new()
    {
        Id = source.Id,
        SourceName = source.SourceName,
        DataStoreName = source.DataStoreName,
        ConnectionName = source.ConnectionName,
        ConnectionType = source.ConnectionType,
        PathValue = source.PathValue,
        ContainerName = source.ContainerName,
        ContainerId = source.ContainerId,
        SupportsPredicatePushdown = source.SupportsPredicatePushdown,
        Priority = source.Priority,
        SourceKind = source.SourceKind,
        SourceDataSetId = source.SourceDataSetId,
        SourceDataSetName = source.SourceDataSetName,
        IsPrimary = source.IsPrimary,
        IsActive = source.IsCurrent && !source.IsDeleted,
        // Why the Id goes out: attaching a transformation addresses the mapping by it
        // (/field-mappings/{id}/transformations), so a client that cannot read it cannot attach one.
        FieldMappings = source.Mappings
            .Where(m => m.IsCurrent && !m.IsDeleted)
            .OrderBy(m => m.Ordinal)
            .Select(m => new DataSetFieldMappingPayload
            {
                Id = m.Id,
                DataSetFieldName = m.LogicalFieldName,
                SourceName = source.SourceName,
                SourceFieldName = m.PhysicalFieldName,
                Ordinal = m.Ordinal
            })
            .ToList()
    };

    internal static DataSetAggregateDto MapToAggregateDto(DataSetAggregateConfiguration aggregate) => new()
    {
        Id = aggregate.Id,
        AggregateColumnName = aggregate.AggregateColumnName,
        GroupByFieldNames = aggregate.GroupByFieldNames,
        AggregateFunctionName = aggregate.AggregateFunctionName,
        InputFieldName = aggregate.InputFieldName,
        DisplayName = aggregate.DisplayName,
        Description = aggregate.Description,
        Ordinal = aggregate.Ordinal
    };

    // ========================================================================
    // Write-side mapping (request DTO -> child configuration), shared by
    // CreateDataSetEndpointBase and UpdateDataSetEndpointBase so both operations
    // compose the same cascade child collections the same way (pattern symmetry).
    // ========================================================================

    /// <summary>Checks each field's datum type and data type, when the request carries fields.</summary>
    /// <param name="fields">The fields the request carries, or <see langword="null"/> when it carries none.</param>
    /// <param name="logger">The logger the refusal is reported through.</param>
    /// <returns>Success, or the first refusal: DatumTypeUnknown, then DataTypeUnknown.</returns>
    /// <remarks>One check for create and update, so both refuse the same field the same way.</remarks>
    internal static IGenericResult ValidateFieldTypes(IList<CreateDataSetFieldRequest>? fields, ILogger logger)
    {
        if (fields is null) return GenericResult.Success();

        var datumTyped = DatumTypeValidator.Validate(fields.Select(f => f.DatumTypeId).OfType<int>(), logger);
        return datumTyped.IsFailure ? datumTyped : ValidateFieldDataTypes(fields, logger);
    }

    /// <summary>Checks the data type each field states against the <c>DataTypes</c> options (FDW-1159).</summary>
    /// <param name="fields">The fields the request carries.</param>
    /// <param name="logger">The logger the refusal is reported through.</param>
    /// <returns>Success, or DataTypeUnknown naming the first refused name and the options.</returns>
    /// <remarks>
    /// A field's data type is the option's name: <c>Int32</c>, never <c>int</c> or <c>System.Int32</c>. A field
    /// that states none is a field nobody has typed yet, which a sketched data set is allowed to hold, so only a
    /// stated name is checked.
    /// </remarks>
    internal static IGenericResult ValidateFieldDataTypes(IEnumerable<CreateDataSetFieldRequest> fields, ILogger logger) =>
        DataTypeValidator.Validate(fields.Select(f => f.DataType).OfType<string>().Where(dataType => dataType.Length > 0), logger);

    /// <summary>Maps composed field requests onto the cascade child collection.</summary>
    /// <param name="fields">The fields as the request states them.</param>
    /// <param name="existing">The fields the data set holds, matched by name; empty on create.</param>
    /// <param name="values">Refuses a value a new field must state, and a clear list that cannot be followed.</param>
    /// <param name="keepsUnsent">
    /// Whether a field the data set already has keeps what the request does not send (FDW-8005). A graph states its fields out whole, so it
    /// does not: only what the request has no member for, and the nullability and filterability it may leave out, come from the stored field.
    /// </param>
    /// <returns>
    /// The fields; otherwise <c>ValueRequired</c> for a new field that does not state its nullability or whether it is filterable, or the
    /// refusal of a clear list.
    /// </returns>
    internal static IGenericResult<List<DataSetFieldConfiguration>> MapFields(
        IList<CreateDataSetFieldRequest> fields, IEnumerable<DataSetFieldConfiguration> existing, DataSetRequestValues values, bool keepsUnsent = true)
    {
        var stored = existing
            .Where(e => !string.IsNullOrEmpty(e.Name))
            .GroupBy(e => e.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var mapped = new List<DataSetFieldConfiguration>(fields.Count);
        foreach (var field in fields)
        {
            var built = stored.TryGetValue(field.Name, out var kept)
                ? MapField(field, keepsUnsent ? kept : Unstated(kept), isNew: false, values)
                : MapField(field, new DataSetFieldConfiguration(), isNew: true, values);
            if (built.IsFailure) return built.ToNewResult<List<DataSetFieldConfiguration>>();
            mapped.Add(built.Value!);
        }

        return GenericResult<List<DataSetFieldConfiguration>>.Success(mapped);
    }

    // What of a stored field a request that states its fields whole does not state: its identity, its binding and, when left out, its
    // nullability and whether it is filterable.
    private static DataSetFieldConfiguration Unstated(DataSetFieldConfiguration stored) => new()
    {
        Id = stored.Id,
        BoundContainerFieldId = stored.BoundContainerFieldId,
        BindingKind = stored.BindingKind,
        BindingConfidence = stored.BindingConfidence,
        IsSystemProvided = stored.IsSystemProvided,
        IsNullable = stored.IsNullable,
        IsFilterable = stored.IsFilterable,
    };

    // The field as it will be stored, over what it holds already (the stored field, or a new configuration for a new one). A field the data
    // set already has keeps its Id, so what cites it (a description, a binding) still does after the save; a new one is left unset and the save
    // cascade mints it, the one place a configuration id is created (FDW-6200).
    private static IGenericResult<DataSetFieldConfiguration> MapField(
        CreateDataSetFieldRequest f, DataSetFieldConfiguration kept, bool isNew, DataSetRequestValues values)
    {
        var cleared = values.Clears("field", f.Name, f.Clear, CreateDataSetFieldRequest.ClearableMembers, f.SentClearableMembers());
        if (cleared.IsFailure) return cleared.ToNewResult<DataSetFieldConfiguration>();

        var nullable = values.Chosen(f.IsNullable, isNew, kept.IsNullable, "field", f.Name, "isNullable");
        if (nullable.IsFailure) return nullable.ToNewResult<DataSetFieldConfiguration>();

        var filterable = values.Chosen(f.IsFilterable, isNew, kept.IsFilterable, "field", f.Name, "isFilterable");
        return filterable.IsFailure
            ? filterable.ToNewResult<DataSetFieldConfiguration>()
            : GenericResult<DataSetFieldConfiguration>.Success(Field(f, nullable.Value, filterable.Value, kept));
    }

    private static DataSetFieldConfiguration Field(CreateDataSetFieldRequest f, bool isNullable, bool isFilterable, DataSetFieldConfiguration kept) =>
        new()
        {
            Id = kept.Id,
            BoundContainerFieldId = kept.BoundContainerFieldId,
            BindingKind = kept.BindingKind,
            BindingConfidence = kept.BindingConfidence,
            IsSystemProvided = kept.IsSystemProvided,
            Name = f.Name,
            IsNullable = isNullable,
            Description = StatedOrKept.Optional(f.Description, kept.Description),
            ClassificationId = StatedOrKept.Value(f.ClassificationId, kept.ClassificationId),
            DatumTypeId = StatedOrKept.Value(f.DatumTypeId, kept.DatumTypeId),
            TypeName = StatedOrKept.Required(f.DataType, kept.TypeName),
            Role = StatedOrKept.Optional(f.Role, kept.Role),
            IsKey = StatedOrKept.Value(f.IsKey, kept.IsKey),
            IsRequired = StatedOrKept.Value(f.IsRequired, kept.IsRequired),
            IsIndexed = StatedOrKept.Value(f.IsIndexed, kept.IsIndexed),
            IsFilterable = isFilterable,
            MaxLength = StatedOrKept.Clearable(f.Clears(CreateDataSetFieldRequest.MaxLengthMember), f.MaxLength, kept.MaxLength),
            DefaultValue = StatedOrKept.ClearableText(f.Clears(CreateDataSetFieldRequest.DefaultValueMember), f.DefaultValue, kept.DefaultValue),
            IsJoinKey = StatedOrKept.Value(f.IsJoinKey, kept.IsJoinKey),
            CalculationName = StatedOrKept.Optional(f.CalculationName, kept.CalculationName),
            Ordinal = StatedOrKept.Value(f.Ordinal, kept.Ordinal)
        };

    /// <summary>Maps composed source requests onto the cascade child collection.</summary>
    /// <remarks>
    /// Why: ContainerId/SourceKind/SourceDataSetId/IsPrimary are mapped here — dropping them (as the
    /// prior implementation did) silently discarded provenance for dataset-of-dataset sources and the
    /// Compound primary-source marker. SourceDataSetName is intentionally NOT taken from the request:
    /// denormalizing it from the resolved source dataset is a separate mechanism (not yet built); no
    /// fallback value is fabricated here.
    /// </remarks>
    /// <param name="sources">The composed source requests.</param>
    /// <param name="existing">
    /// The sources already persisted under this dataset, so a source that is being edited keeps the
    /// identity it already has, and the kind, priority and pushdown the request does not state. Empty on create.
    /// </param>
    /// <param name="values">Refuses a new source that does not state its kind, priority or pushdown (FDW-3931).</param>
    /// <returns>The sources, or <c>ValueRequired</c> naming a new source's missing value.</returns>
    internal static IGenericResult<List<DataSetSourceConfiguration>> MapSources(
        IList<CreateDataSetSourceRequest> sources,
        IEnumerable<DataSetSourceConfiguration> existing,
        DataSetRequestValues values)
    {
        var prior = existing
            .Where(e => !string.IsNullOrEmpty(e.SourceName))
            .GroupBy(e => e.SourceName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var mapped = new List<DataSetSourceConfiguration>(sources.Count);
        foreach (var source in sources)
        {
            var built = prior.TryGetValue(source.SourceName, out var stored)
                ? MapSource(source, stored, isNew: false, values)
                : MapSource(source, new DataSetSourceConfiguration(), isNew: true, values);
            if (built.IsFailure) return built.ToNewResult<List<DataSetSourceConfiguration>>();
            mapped.Add(built.Value!);
        }

        return GenericResult<List<DataSetSourceConfiguration>>.Success(mapped);
    }

    // The source as it will be stored, over what it holds already (the stored source, or a new configuration for a new one): a source the data
    // set already has keeps every value the request does not send (FDW-8005); a new one states its kind, priority and pushdown (FDW-3931).
    private static IGenericResult<DataSetSourceConfiguration> MapSource(
        CreateDataSetSourceRequest s, DataSetSourceConfiguration kept, bool isNew, DataSetRequestValues values)
    {
        var cleared = values.Clears("source", s.SourceName, s.Clear, CreateDataSetSourceRequest.ClearableMembers, s.SentClearableMembers());
        if (cleared.IsFailure) return cleared.ToNewResult<DataSetSourceConfiguration>();

        var kind = values.ChosenText(s.SourceKind, isNew, kept.SourceKind, "source", s.SourceName, "sourceKind");
        if (kind.IsFailure) return kind.ToNewResult<DataSetSourceConfiguration>();

        var priority = values.Chosen(s.Priority, isNew, kept.Priority, "source", s.SourceName, "priority");
        if (priority.IsFailure) return priority.ToNewResult<DataSetSourceConfiguration>();

        var pushdown = values.Chosen(s.SupportsPredicatePushdown, isNew, kept.SupportsPredicatePushdown, "source", s.SourceName, "supportsPredicatePushdown");
        if (pushdown.IsFailure) return pushdown.ToNewResult<DataSetSourceConfiguration>();

        var mappings = MapFieldMappings(s, kind.Value!, kept, values);
        return mappings.IsFailure
            ? mappings.ToNewResult<DataSetSourceConfiguration>()
            : GenericResult<DataSetSourceConfiguration>.Success(Source(s, kind.Value!, priority.Value, pushdown.Value, mappings.Value!, kept));
    }

    // A source the dataset already has keeps its Id; a genuinely new one is left unset and the save cascade mints it, which is the one place a
    // configuration id is created. The data set a source reads keeps its stored name only while it is the same data set.
    private static DataSetSourceConfiguration Source(
        CreateDataSetSourceRequest s, string kind, int priority, bool pushdown, List<DataSetFieldMappingConfiguration> mappings,
        DataSetSourceConfiguration kept)
    {
        var sourceDataSetId = StatedOrKept.Clearable(s.Clears(CreateDataSetSourceRequest.SourceDataSetIdMember), s.SourceDataSetId, kept.SourceDataSetId);
        return new DataSetSourceConfiguration
        {
            Id = kept.Id,
            Name = s.SourceName,
            SourceName = s.SourceName,
            DataStoreName = StatedOrKept.Required(s.DataStoreName, kept.DataStoreName),
            ConnectionName = StatedOrKept.Required(s.ConnectionName, kept.ConnectionName),
            ConnectionType = StatedOrKept.Required(s.ConnectionType, kept.ConnectionType),
            PathValue = StatedOrKept.Required(s.PathValue, kept.PathValue),
            ContainerName = StatedOrKept.Required(s.ContainerName, kept.ContainerName),
            ContainerId = StatedOrKept.Clearable(s.Clears(CreateDataSetSourceRequest.ContainerIdMember), s.ContainerId, kept.ContainerId),
            SupportsPredicatePushdown = pushdown,
            Priority = priority,
            MapperTypeName = StatedOrKept.Optional(s.MapperTypeName, kept.MapperTypeName),
            SourceKind = kind,
            SourceDataSetId = sourceDataSetId,
            SourceDataSetName = sourceDataSetId == kept.SourceDataSetId ? kept.SourceDataSetName : null,
            RecordSelector = kept.RecordSelector,
            FieldMappingIds = kept.FieldMappingIds,
            IsPrimary = StatedOrKept.Value(s.IsPrimary, kept.IsPrimary),
            HttpEndpoint = StatedOrKept.Optional(s.HttpEndpoint, kept.HttpEndpoint),
            HttpMethod = StatedOrKept.Optional(s.HttpMethod, kept.HttpMethod),
            FilePath = StatedOrKept.Optional(s.FilePath, kept.FilePath),
            FileFormat = StatedOrKept.Optional(s.FileFormat, kept.FileFormat),
            Mappings = mappings
        };
    }

    /// <summary>Maps one source request's field mappings onto the source's stored mapping list.</summary>
    /// <remarks>
    /// A null list on the request leaves the stored mappings as they are, and a source with nothing
    /// stored has none to leave. A list replaces them, each keeping the Id the stored source gives its
    /// field (<see cref="DataSetSourceConfiguration.MappingIdFor"/>), so the transformations attached to
    /// it stay attached. The mapping's kind is its source's kind: the request's mapping shape does not
    /// carry one. Callers must run <see cref="ValidateFieldMappings"/> first — this method never validates.
    /// </remarks>
    // A list that is sent replaces the source's mappings, so each item states what its caller chooses, its ordinal included (FDW-8005).
    private static IGenericResult<List<DataSetFieldMappingConfiguration>> MapFieldMappings(
        CreateDataSetSourceRequest source, string sourceKind, DataSetSourceConfiguration kept, DataSetRequestValues values)
    {
        if (source.FieldMappings is null)
            return GenericResult<List<DataSetFieldMappingConfiguration>>.Success(kept.Mappings);

        var mapped = new List<DataSetFieldMappingConfiguration>(source.FieldMappings.Count);
        foreach (var m in source.FieldMappings)
        {
            var ordinal = values.Required(m.Ordinal, "mapping", m.DataSetFieldName, "ordinal");
            if (ordinal.IsFailure) return ordinal.ToNewResult<List<DataSetFieldMappingConfiguration>>();

            mapped.Add(new DataSetFieldMappingConfiguration
            {
                // A source that is new has no mapping identities yet; each is left for the cascade to mint.
                Id = kept.MappingIdFor(m.DataSetFieldName),
                Name = m.DataSetFieldName,
                LogicalFieldName = m.DataSetFieldName,
                SourceKind = sourceKind,
                // An empty source field on the wire is the absence of one; the column spells that NULL.
                PhysicalFieldName = string.IsNullOrEmpty(m.SourceFieldName) ? null : m.SourceFieldName,
                Ordinal = ordinal.Value
            });
        }

        return GenericResult<List<DataSetFieldMappingConfiguration>>.Success(mapped);
    }

    /// <summary>
    /// The keys a request states, in its order: a key the data set already has keeps its identity, and its type when the request states none; a
    /// new key states a type a data set key may have (FDW-8042).
    /// </summary>
    /// <param name="keys">The keys the request states: they replace the stored ones.</param>
    /// <param name="existing">The keys the data set holds, matched by key name; empty on create.</param>
    /// <param name="values">Refuses a key type that may not be a data set key's.</param>
    /// <returns>The keys, or <c>DataSetKeyTypeNotAllowed</c> naming the first refused one.</returns>
    internal static IGenericResult<List<DataSetKeyFieldConfiguration>> MapKeyFields(
        IList<DataSetKeyFieldPayload> keys, IEnumerable<DataSetKeyFieldConfiguration> existing, DataSetRequestValues values)
    {
        var stored = existing.GroupBy(key => key.KeyName, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var mapped = new List<DataSetKeyFieldConfiguration>(keys.Count);
        foreach (var key in keys)
        {
            var kept = stored.GetValueOrDefault(key.KeyName);
            var type = kept is not null && key.KeyType is null
                ? GenericResult<string>.Success(kept.KeyType)
                : values.KeyType(key.KeyName, key.KeyType);
            if (type.IsFailure) return type.ToNewResult<List<DataSetKeyFieldConfiguration>>();

            mapped.Add(new DataSetKeyFieldConfiguration
            {
                Id = kept is null ? default : kept.Id,
                KeyName = key.KeyName,
                KeyType = type.Value!,
                Ordinal = mapped.Count
            });
        }

        return GenericResult<List<DataSetKeyFieldConfiguration>>.Success(mapped);
    }

    /// <summary>The caching to store for an update that states a caching block: what the block leaves out keeps the stored value (FDW-8005).</summary>
    [ApprovedFallback("an update that omits a field keeps the stored value")]
    internal static DataSetCachingPayload CachingToStore(DataSetCachingPayload sent, CachingConfiguration? stored) =>
        stored is null
            ? sent
            : new DataSetCachingPayload
            {
                Enabled = sent.Enabled ?? stored.Enabled,
                DurationMinutes = sent.DurationMinutes ?? stored.DurationMinutes,
                KeyPattern = sent.KeyPattern ?? stored.KeyPattern,
            };

    /// <summary>Maps a request's filter conditions onto the cascade child collection saved to <c>data.DataSetFilter</c> (FDW-4997).</summary>
    /// <remarks>Mapped as stated, in the order the request lists them; <see cref="ValidateSaved"/> checks them before anything is written.</remarks>
    internal static List<DataSetFilterConditionConfiguration> MapFilters(IEnumerable<DataSetFilterConditionPayload> filters) =>
        [.. filters.Select((f, i) => new DataSetFilterConditionConfiguration
        {
            FieldName = f.FieldName,
            Operator = f.Operator,
            Value = f.Value,
            DataType = f.DataType,
            Ordinal = i
        })];

    /// <summary>Maps a data set's own federation option values onto the child collection saved to <c>data.DataSetFederationOption</c> (FDW-6901).</summary>
    /// <param name="options">The values the request states.</param>
    /// <returns>The values, in the order the request lists them.</returns>
    internal static List<DataSetFederationOptionConfiguration> MapFederationOptions(IEnumerable<DataSetFederationOptionPayload> options) =>
        [.. options.Select(o => new DataSetFederationOptionConfiguration { Id = Guid.CreateVersion7(), Name = o.Name, OptionName = o.Name, OptionValue = o.Value })];

    /// <summary>Maps join requests onto the cascade child collection saved to <c>data.DataSetJoin</c>.</summary>
    /// <remarks>
    /// A join's position in the request is its <c>Ordinal</c>: joins run in the order they were authored. A column pair's position within its
    /// join is its <c>Ordinal</c> too, and <see cref="JoinedDataSetRules"/> checks the pairs before anything is written (FDW-6808).
    /// </remarks>
    internal static List<DataSetJoinConfiguration> MapJoins(IList<DataSetJoinPayload> joins) =>
        joins.Select((j, i) => new DataSetJoinConfiguration
        {
            LeftSourceName = j.LeftSource,
            RightSourceName = j.RightSource,
            JoinType = j.JoinType,
            Columns = [.. j.Columns.Select((c, k) => new DataSetJoinColumnConfiguration { LeftFieldName = c.LeftField, RightFieldName = c.RightField, Ordinal = k })],
            Ordinal = i
        }).ToList();

    /// <summary>Checks that each filter states its operator and data type: a choice its caller makes, never assumed (FDW-3931).</summary>
    /// <param name="filters">The filters the request carries.</param>
    /// <param name="name">The data set's name, for the message.</param>
    /// <param name="logger">The logger the refusal is reported through.</param>
    /// <returns>Success, or <c>ValueRequired</c> naming the first filter that leaves one out.</returns>
    internal static IGenericResult<bool> ValidateFilters(IEnumerable<DataSetFilterConditionPayload> filters, string name, ILogger logger)
    {
        foreach (var filter in filters)
        {
            var missing = string.IsNullOrWhiteSpace(filter.Operator) ? "operator" : string.IsNullOrWhiteSpace(filter.DataType) ? "dataType" : null;
            if (missing is not null)
            {
                return GenericResult<bool>.Failure(
                    DataSetsResultCodes.ValueRequired, logger,
                    ResultDetails.Create("name", name, "part", "filter", "partName", filter.FieldName).With("field", missing));
            }
        }

        return GenericResult<bool>.Success(true);
    }

    /// <summary>
    /// Maps the caching request onto the (currently non-persisted, FDW-3943) caching configuration. A value the block leaves out is the one
    /// the data set kind declares, or a host's override of it (FDW-3956).
    /// </summary>
    /// <param name="caching">The caching block the request sends; null for none.</param>
    /// <param name="implementation">The data set's kind, which declares the caching defaults.</param>
    /// <param name="values">Resolves a value the block leaves out.</param>
    /// <returns>The caching configuration, null when the request sends none, or the refusal naming a value the kind declares none of.</returns>
    internal static IGenericResult<CachingConfiguration?> MapCaching(
        DataSetCachingPayload? caching, string implementation, DataSetRequestValues values)
    {
        if (caching is null) return GenericResult<CachingConfiguration?>.Success(null);

        var enabled = values.Declared(caching.Enabled, implementation, DataSetDeclaredDefaults.CachingEnabled, "caching.enabled");
        if (enabled.IsFailure) return enabled.ToNewResult<CachingConfiguration?>();

        var duration = values.Declared(caching.DurationMinutes, implementation, DataSetDeclaredDefaults.CachingDurationMinutes, "caching.durationMinutes");
        if (duration.IsFailure) return duration.ToNewResult<CachingConfiguration?>();

        var keyPattern = values.DeclaredText(caching.KeyPattern, implementation, DataSetDeclaredDefaults.CachingKeyPattern, "caching.keyPattern");
        if (keyPattern.IsFailure) return keyPattern.ToNewResult<CachingConfiguration?>();

        return GenericResult<CachingConfiguration?>.Success(new CachingConfiguration
        {
            Enabled = enabled.Value,
            DurationMinutes = duration.Value,
            KeyPattern = keyPattern.Value
        });
    }

    /// <summary>Maps aggregate requests onto the cascade child collection saved to <c>data.DataSetAggregate</c>.</summary>
    /// <param name="aggregates">The aggregates the request states: they replace the stored ones.</param>
    /// <param name="values">Refuses an aggregate that does not state its ordinal (FDW-8005).</param>
    /// <returns>The aggregates, or <c>ValueRequired</c> naming one that states no ordinal.</returns>
    internal static IGenericResult<List<DataSetAggregateConfiguration>> MapAggregates(
        IList<CreateDataSetAggregateRequest> aggregates, DataSetRequestValues values)
    {
        var mapped = new List<DataSetAggregateConfiguration>(aggregates.Count);
        foreach (var a in aggregates)
        {
            var ordinal = values.Required(a.Ordinal, "aggregate", a.AggregateColumnName, "ordinal");
            if (ordinal.IsFailure) return ordinal.ToNewResult<List<DataSetAggregateConfiguration>>();

            mapped.Add(new DataSetAggregateConfiguration
            {
                AggregateColumnName = a.AggregateColumnName,
                GroupByFieldNames = a.GroupByFieldNames,
                AggregateFunctionName = a.AggregateFunctionName,
                InputFieldName = a.InputFieldName,
                DisplayName = a.DisplayName,
                Description = a.Description,
                Ordinal = ordinal.Value
            });
        }

        return GenericResult<List<DataSetAggregateConfiguration>>.Success(mapped);
    }

    // ========================================================================
    // Fail-loud validation shared by create + update (NO FALLBACKS: a missing or
    // unregistered strategy/function fails the request rather than persisting a
    // dataset that would fail loudly later, at execution time, instead).
    // ========================================================================

    /// <summary>
    /// Validates that a strategy a Federated dataset states is a registered <c>FederationStrategies</c> member (one that states none reads under the configured default, FDW-6806) and
    /// that a non-Federated dataset does not carry one.
    /// </summary>
    internal static IGenericResult<bool> ValidateFederationStrategy(
        string? implementation, string? federationStrategy, string dataSetName, ILogger logger)
    {
        var isFederated = string.Equals(implementation, "Federated", StringComparison.OrdinalIgnoreCase);

        if (isFederated)
        {
            // A Federated data set that states no strategy reads under the configured default (FDW-6806); one it states must be a member.
            if (!string.IsNullOrWhiteSpace(federationStrategy) && ReferenceEquals(FederationStrategies.ByName(federationStrategy), FederationStrategies.NotFound))
            {
                return GenericResult<bool>.Failure(
                    DataSetsResultCodes.FederationStrategyInvalid, logger,
                    ResultDetails.Create("name", dataSetName, "federationStrategy", federationStrategy));
            }
        }
        else if (!string.IsNullOrWhiteSpace(federationStrategy))
        {
            return GenericResult<bool>.Failure(
                DataSetsResultCodes.FederationStrategyNotAllowed, logger,
                ResultDetails.Create("name", dataSetName, "implementation", implementation ?? string.Empty));
        }

        return GenericResult<bool>.Success(true);
    }

    /// <summary>
    /// The rules a data set's own parts keep before it is saved, run over the whole configuration as it will be stored: its filter conditions
    /// can be kept (<see cref="DataSetFilters"/>, FDW-4997), every join names two of its sources (<see cref="JoinedDataSetRules"/>), and a
    /// Compound one's mappings name every column it reads (<see cref="CompoundMappingRules"/>, FDW-5022). Each join states a type that
    /// joins (FDW-5087, FDW-5099): a join with no type, an unknown one or None is refused, never stored as Inner. The same rules run again
    /// when the data set is read.
    /// </summary>
    /// <param name="config">The data set as it will be saved: built from a create request, or a stored one with an update merged over it.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or the first refusal.</returns>
    internal static IGenericResult ValidateSaved(IDataSetImplementationConfiguration config, ILogger logger)
    {
        // A filter condition the data set cannot keep is refused, never stored to be dropped at read (FDW-4997).
        var filters = DataSetFilters.Expression(config, logger);
        if (filters.IsFailure)
            return filters;

        // A data set's own federation option values are refused at save as a read would refuse them (FDW-6901).
        if (config is IFederatedDataSetConfiguration { FederationOptions.Count: > 0 } federated
            && FederationResolution.Check(config.Name, [.. federated.FederationOptions], logger) is { IsFailure: true } options)
            return options;

        if (config is ICompoundDataSetConfiguration compound)
            return CompoundMappingRules.Validate(compound, logger);

        return config is IJoinedDataSetConfiguration joined ? JoinedDataSetRules.Validate(joined, logger) : GenericResult.Success();
    }

    /// <summary>
    /// Validates that a request states only what the data set's kind has: joins and a statement of how the sources combine on a Compound or
    /// Federated one, federation option values on a Federated one, aggregates on a Simple one (FDW-1031). A value the kind has no place for
    /// is refused, never ignored (FDW-6807).
    /// </summary>
    internal static IGenericResult<bool> ValidateKindParts(
        string implementation, bool hasJoins, bool hasAggregates, string? sourceCombination, bool hasFederationOptions, string dataSetName, ILogger logger)
    {
        var isSimple = string.Equals(implementation, SimpleDataSetConfiguration.ImplementationName, StringComparison.Ordinal);

        if (isSimple && (hasJoins || !string.IsNullOrWhiteSpace(sourceCombination)))
        {
            return GenericResult<bool>.Failure(
                DataSetsResultCodes.JoinsNotAllowed, logger,
                ResultDetails.Create("name", dataSetName, "implementation", implementation));
        }

        if (hasFederationOptions && !string.Equals(implementation, FederatedDataSetConfiguration.ImplementationName, StringComparison.Ordinal))
        {
            return GenericResult<bool>.Failure(
                DataSetsResultCodes.FederationStrategyNotAllowed, logger,
                ResultDetails.Create("name", dataSetName, "implementation", implementation));
        }

        if (hasAggregates && !isSimple)
        {
            return GenericResult<bool>.Failure(
                DataSetsResultCodes.AggregatesNotAllowed, logger,
                ResultDetails.Create("name", dataSetName, "implementation", implementation));
        }

        return GenericResult<bool>.Success(true);
    }

    /// <summary>
    /// Validates each aggregate measure request: column/input field names required, aggregate function
    /// resolves against <c>AggregationFunctions</c>, and groupByFieldNames splits into non-empty elements.
    /// </summary>
    internal static IGenericResult<bool> ValidateAggregates(
        IList<CreateDataSetAggregateRequest> aggregates, string dataSetName, ILogger logger)
    {
        foreach (var aggregate in aggregates)
        {
            if (string.IsNullOrWhiteSpace(aggregate.AggregateColumnName) || string.IsNullOrWhiteSpace(aggregate.InputFieldName))
            {
                return GenericResult<bool>.Failure(
                    DataSetsResultCodes.AggregateColumnNameRequired, logger,
                    ResultDetails.Create("name", dataSetName));
            }

            if (ReferenceEquals(AggregationFunctions.ByName(aggregate.AggregateFunctionName), AggregationFunctions.NotFound))
            {
                return GenericResult<bool>.Failure(
                    DataSetsResultCodes.AggregateFunctionInvalid, logger,
                    ResultDetails.Create("name", dataSetName, "aggregateFunctionName", aggregate.AggregateFunctionName));
            }

            if (string.IsNullOrWhiteSpace(aggregate.GroupByFieldNames)
                || aggregate.GroupByFieldNames.Split(',').Any(g => string.IsNullOrWhiteSpace(g)))
            {
                return GenericResult<bool>.Failure(
                    DataSetsResultCodes.AggregateGroupByEmpty, logger,
                    ResultDetails.Create("name", dataSetName, "aggregateColumnName", aggregate.AggregateColumnName));
            }
        }

        return GenericResult<bool>.Success(true);
    }

    /// <summary>
    /// Validates each source's replacement field mappings by the one rule every replace path uses
    /// (<see cref="DataSetSourceConfiguration.ValidateMappingFields"/>). A source whose request carries
    /// no mappings keeps its stored ones and has nothing to validate.
    /// </summary>
    internal static IGenericResult<bool> ValidateFieldMappings(
        IList<CreateDataSetSourceRequest> sources, string dataSetName, ILogger logger)
    {
        foreach (var source in sources)
        {
            if (source.FieldMappings is null) continue;

            var validation = DataSetSourceConfiguration.ValidateMappingFields(
                source.FieldMappings.Select(m => m.DataSetFieldName), dataSetName, source.SourceName, logger);
            if (validation.IsFailure) return validation;
        }

        return GenericResult<bool>.Success(true);
    }
}
