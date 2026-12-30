using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;
using OptionTransformTypes = Fdw.Services.Etl.Abstractions.OptionTypes.TransformTypes;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// Transform type that aggregates records by grouping and applying aggregate functions.
/// </summary>
/// <remarks>
/// Why: aggregation is inherently set-based (it reduces N rows to M groups) — there is no meaningful
/// single-record aggregation, so <see cref="Transform"/> always fails loud and the real work lives in
/// <see cref="TransformBatch"/>, invoked by the set-based transform fold.
/// </remarks>
[TypeOption(typeof(OptionTransformTypes), "Aggregate")]
public sealed class AggregateTransformType : TransformTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AggregateTransformType"/> class.
    /// </summary>
    public AggregateTransformType() : base(
        name: "Aggregate",
        displayName: "Aggregation",
        description: "Aggregates records by grouping and applying functions like SUM, COUNT, AVG, MIN, MAX",
        category: "Aggregate",
        modifiesStructure: true,
        canFilterRecords: true,
        inputPorts: ["input"],
        outputPorts: ["output"])
    {
    }

    /// <inheritdoc />
    public override bool RequiresCompleteInput => true;

    private static readonly StageMember[] OwnedMembers =
    [
        new("aggregation", "Aggregation", true, "Group-by fields and the aggregates computed per group")
    ];

    /// <inheritdoc />
    public override IReadOnlyList<StageMember> Members => OwnedMembers;

    /// <inheritdoc />
    [ReturnsResultCodes(91015)]
    public override Task<Result<IDictionary<string, object?>>> Transform(
        IDictionary<string, object?> input,
        IGenericConfiguration configuration,
        ITransformContext context,
        CancellationToken cancellationToken = default)
    {
        var name = configuration is PipelineTransformConfiguration { Name: { } named } ? named : Name;
        return Task.FromResult<Result<IDictionary<string, object?>>>(Failure.From(EtlLog<AggregateTransformType>.TransformRequiresBatchExecution(context.Logger.ForOwner<AggregateTransformType>(), name)));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61003)]
    [ReturnsResultCodeRange(61006, 61007)]
    public override Task<Result<IEnumerable<IDictionary<string, object?>>>> TransformBatch(
        IEnumerable<IDictionary<string, object?>> inputs,
        IGenericConfiguration configuration,
        ITransformContext context,
        CancellationToken cancellationToken = default)
    {
        if (configuration is not PipelineTransformConfiguration config)
        {
            return Task.FromResult<Result<IEnumerable<IDictionary<string, object?>>>>(Failure.From(EtlLog<AggregateTransformType>.WrongConfigurationType(context.Logger.ForOwner<AggregateTransformType>(), "Aggregate", configuration.GetType().Name)));
        }

        if (config.GroupByFields.Count == 0 || config.Aggregations.Count == 0)
        {
            return Task.FromResult<Result<IEnumerable<IDictionary<string, object?>>>>(Failure.From(EtlLog<AggregateTransformType>.AggregateParamsMissing(context.Logger.ForOwner<AggregateTransformType>(), config.Name)));
        }

        var inputList = inputs.ToList();
        var groupByFields = config.GroupByFields.OrderBy(f => f.Ordinal).Select(f => f.FieldName).ToList();

        var groups = inputList.GroupBy(
            record => string.Join("|", groupByFields.Select(f =>
                record.TryGetValue(f, out var v) ? v?.ToString() ?? string.Empty : "")),
            StringComparer.OrdinalIgnoreCase);

        var results = new List<IDictionary<string, object?>>();

        foreach (var group in groups)
        {
            // Why per group (FDW-7428): this stage holds the whole input, so a cancel can land only here; the grouping itself runs in the first step of the enumeration.
            cancellationToken.ThrowIfCancellationRequested();
            var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            var groupRecords = group.ToList();
            var firstRecord = groupRecords[0];

            foreach (var field in groupByFields)
            {
                if (firstRecord.TryGetValue(field, out var value))
                {
                    result[field] = value;
                }
            }

            foreach (var agg in config.Aggregations.OrderBy(a => a.ExecutionOrder))
            {
                var function = AggregateFunctions.ByName(agg.AggregateFunction);
                if (function == AggregateFunctions.NotFound)
                {
                    return Task.FromResult<Result<IEnumerable<IDictionary<string, object?>>>>(Failure.From(EtlLog<AggregateTransformType>.UnknownAggregateFunction(context.Logger.ForOwner<AggregateTransformType>(), agg.AggregateFunction, config.Name)));
                }

                var values = groupRecords
                    .Where(r => r.TryGetValue(agg.SourceField, out var v) && v != null)
                    .Select(r => r[agg.SourceField])
                    .ToList();

                result[agg.OutputField] = values.Count == 0 ? null : function.Apply(values);
            }

            results.Add(result);
        }

        EtlLog<AggregateTransformType>.AggregateGrouped(context.Logger.ForOwner<AggregateTransformType>(), config.Name, inputList.Count, results.Count, string.Join(",", groupByFields));

        return Task.FromResult(Result<IEnumerable<IDictionary<string, object?>>>.Succeeded(results));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61003)]
    [ReturnsResultCodeRange(61006, 61007)]
    public override Result MapSpecToConfiguration(ITransformOperationSpec spec, IGenericConfiguration target, ILogger logger)
    {
        if (target is not PipelineTransformConfiguration config)
        {
            return Failure.From(EtlLog<AggregateTransformType>.WrongConfigurationType(logger.ForOwner<AggregateTransformType>(), spec.Name, target.GetType().Name));
        }

        if (spec.GroupByFields.Count == 0 || spec.Aggregations.Count == 0)
        {
            return Failure.From(EtlLog<AggregateTransformType>.AggregateParamsMissing(logger.ForOwner<AggregateTransformType>(), spec.Name));
        }

        foreach (var agg in spec.Aggregations)
        {
            if (AggregateFunctions.ByName(agg.Function) == AggregateFunctions.NotFound)
            {
                return Failure.From(EtlLog<AggregateTransformType>.UnknownAggregateFunction(logger.ForOwner<AggregateTransformType>(), agg.Function, spec.Name));
            }
        }

        config.GroupByFields = spec.GroupByFields
            .Select((field, ordinal) => new PipelineTransformGroupByFieldConfiguration
            {
                Name = field,
                FieldName = field,
                Ordinal = ordinal
            })
            .ToList();

        config.Aggregations = spec.Aggregations
            .Select((agg, executionOrder) => new PipelineTransformAggregationConfiguration
            {
                Name = agg.OutputField,
                SourceField = agg.SourceField,
                AggregateFunction = agg.Function,
                OutputField = agg.OutputField,
                ExecutionOrder = executionOrder
            })
            .ToList();

        EtlLog<AggregateTransformType>.TransformSpecMapped(logger.ForOwner<AggregateTransformType>(), spec.Name, spec.OperationType);
        return Result.Succeeded();
    }
}
