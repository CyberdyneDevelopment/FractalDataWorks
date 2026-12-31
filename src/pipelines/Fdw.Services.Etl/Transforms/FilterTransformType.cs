using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Etl.Predicates;
using Microsoft.Extensions.Logging;
using OptionTransformTypes = Fdw.Services.Etl.Abstractions.OptionTypes.TransformTypes;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// Transform type that filters records based on a condition.
/// </summary>
/// <remarks>
/// The condition is written in the pipeline's condition language (see <see cref="RecordPredicates"/>) and read strictly: a
/// condition that cannot be read is refused when the pipeline is saved or validated and fails the run, naming the text. It
/// is never a condition that every record meets.
/// </remarks>
[TypeOption(typeof(OptionTransformTypes), "Filter")]
public sealed class FilterTransformType : TransformTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FilterTransformType"/> class.
    /// </summary>
    public FilterTransformType() : base(
        name: "Filter",
        displayName: "Record Filter",
        description: "Filters records based on an expression - records not matching are excluded",
        category: "Filter",
        modifiesStructure: false,
        canFilterRecords: true,
        inputPorts: ["input"],
        outputPorts: ["output"])
    {
    }

    private static readonly StageMember[] OwnedMembers =
    [
        new("filterExpression", "Expression", true, "The condition a record must meet to stay; may reference {{run parameters}}")
    ];

    /// <inheritdoc />
    public override IReadOnlyList<StageMember> Members => OwnedMembers;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Task<Result<IDictionary<string, object?>>> Transform(
        IDictionary<string, object?> input,
        IGenericConfiguration configuration,
        ITransformContext context,
        CancellationToken cancellationToken = default)
    {
        if (configuration is not PipelineTransformConfiguration config)
        {
            return Task.FromResult<Result<IDictionary<string, object?>>>(Failure.From(EtlLog<FilterTransformType>.WrongConfigurationType(context.Logger.ForOwner<FilterTransformType>(), "Filter", configuration.GetType().Name)));
        }

        if (string.IsNullOrWhiteSpace(config.FilterExpression))
        {
            return Task.FromResult<Result<IDictionary<string, object?>>>(Failure.From(EtlLog<FilterTransformType>.FilterExpressionMissing(context.Logger.ForOwner<FilterTransformType>(), config.Name)));
        }

        var expression = PipelineRunParameterReferences.Resolve(
            string.Concat("transform '", config.Name, "'"), config.FilterExpression, context.Parameters, context.Logger.ForOwner<FilterTransformType>());
        if (!expression.HasSucceeded(out var expressionValue))
        {
            return Task.FromResult(expression.PassUp<IDictionary<string, object?>>());
        }

        var condition = FilterStageCondition.Prepare(expressionValue!, context);
        if (!condition.HasSucceeded(out var conditionValue))
        {
            return Task.FromResult(condition.PassUp<IDictionary<string, object?>>());
        }

        var passes = conditionValue!.Passes(input);
        if (!passes.HasSucceeded(out var passesValue))
        {
            return Task.FromResult(passes.PassUp<IDictionary<string, object?>>());
        }

        if (passesValue)
        {
            return Task.FromResult(Result<IDictionary<string, object?>>.Succeeded(input));
        }

        // Return null to indicate record should be filtered out
        return Task.FromResult(Result<IDictionary<string, object?>>.NoValue());
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Task<Result<IEnumerable<IDictionary<string, object?>>>> TransformBatch(
        IEnumerable<IDictionary<string, object?>> inputs,
        IGenericConfiguration configuration,
        ITransformContext context,
        CancellationToken cancellationToken = default)
    {
        if (configuration is not PipelineTransformConfiguration config)
        {
            return Task.FromResult<Result<IEnumerable<IDictionary<string, object?>>>>(Failure.From(EtlLog<FilterTransformType>.WrongConfigurationType(context.Logger.ForOwner<FilterTransformType>(), "Filter", configuration.GetType().Name)));
        }

        if (string.IsNullOrWhiteSpace(config.FilterExpression))
        {
            return Task.FromResult<Result<IEnumerable<IDictionary<string, object?>>>>(Failure.From(EtlLog<FilterTransformType>.FilterExpressionMissing(context.Logger.ForOwner<FilterTransformType>(), config.Name)));
        }

        var expression = PipelineRunParameterReferences.Resolve(
            string.Concat("transform '", config.Name, "'"), config.FilterExpression, context.Parameters, context.Logger.ForOwner<FilterTransformType>());
        if (!expression.HasSucceeded(out var expressionValue))
        {
            return Task.FromResult(expression.PassUp<IEnumerable<IDictionary<string, object?>>>());
        }

        var condition = FilterStageCondition.Prepare(expressionValue!, context);
        if (!condition.HasSucceeded(out var conditionValue))
        {
            return Task.FromResult(condition.PassUp<IEnumerable<IDictionary<string, object?>>>());
        }

        var results = new List<IDictionary<string, object?>>();

        foreach (var input in inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var passes = conditionValue!.Passes(input);
            if (!passes.HasSucceeded(out var passesValue))
            {
                return Task.FromResult(passes.PassUp<IEnumerable<IDictionary<string, object?>>>());
            }

            if (passesValue)
            {
                results.Add(input);
            }
        }

        return Task.FromResult(Result<IEnumerable<IDictionary<string, object?>>>.Succeeded(results));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21000, 61003, 61011, 90002, 91010)]
    public override Result MapSpecToConfiguration(ITransformOperationSpec spec, IGenericConfiguration target, ILogger logger)
    {
        if (target is not PipelineTransformConfiguration config)
        {
            return Failure.From(EtlLog<FilterTransformType>.WrongConfigurationType(logger.ForOwner<FilterTransformType>(), spec.Name, target.GetType().Name));
        }

        if (string.IsNullOrWhiteSpace(spec.FilterExpression))
        {
            return Failure.From(EtlLog<FilterTransformType>.FilterExpressionMissing(logger.ForOwner<FilterTransformType>(), spec.Name));
        }

        // The text is read here, with any {{parameter}} placeholders still in it, so a condition that cannot be read is
        // refused when the pipeline is saved or validated and not first met by a run.
        var read = RecordPredicates.Parse(spec.FilterExpression, logger);
        if (!read.HasSucceeded(out _))
        {
            return read.PassUp();
        }

        config.FilterExpression = spec.FilterExpression;

        EtlLog<FilterTransformType>.TransformSpecMapped(logger.ForOwner<FilterTransformType>(), spec.Name, spec.OperationType);
        return Result.Succeeded();
    }
}
