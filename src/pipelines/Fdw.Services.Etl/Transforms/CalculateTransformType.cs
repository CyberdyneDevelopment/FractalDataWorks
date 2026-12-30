using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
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
/// Transform type that calculates new fields based on expressions.
/// </summary>
/// <remarks>
/// Why: reads the typed <see cref="PipelineTransformConfiguration.Calculations"/> cascade children
/// (ordered by <c>ExecutionOrder</c>) instead of the deleted <c>ConfigurationJson</c> blob.
/// <para>
/// Expressions are evaluated by the one evaluator below. There used to be a <c>FormulaLanguage</c>
/// on each calculation, resolved against a <c>FormulaLanguages</c> collection, choosing between this
/// evaluator and an <c>IExpressionEvaluator</c> engine. The collection had exactly one option and the
/// interface had no implementation anywhere, so the choice had one reachable outcome and the engine
/// branch could never be taken — a selector, a lookup, a config column and two error paths, all to
/// arrive where control already was. It is gone; adding a real second evaluator is the point at which
/// a way to choose between them is worth building.
/// </para>
/// </remarks>
[TypeOption(typeof(OptionTransformTypes), "Calculate")]
public sealed class CalculateTransformType : TransformTypeBase
{
    private static readonly string[] AdditionSeparator = [" + "];
    private static readonly string[] MultiplicationSeparator = [" * "];
    private static readonly string[] DivisionSeparator = [" / "];
    private static readonly string[] SubtractionSeparator = [" - "];

    /// <summary>
    /// Initializes a new instance of the <see cref="CalculateTransformType"/> class.
    /// </summary>
    public CalculateTransformType() : base(
        name: "Calculate",
        displayName: "Calculated Field",
        description: "Creates new fields by evaluating expressions or formulas",
        category: "Transform",
        modifiesStructure: true,
        canFilterRecords: false,
        inputPorts: ["input"],
        outputPorts: ["output"])
    {
    }

    private static readonly StageMember[] OwnedMembers =
    [
        new("calculation", "Calculation", true, "Computed columns added to each record")
    ];

    /// <inheritdoc />
    public override IReadOnlyList<StageMember> Members => OwnedMembers;

    /// <inheritdoc />
    [ReturnsResultCodes(91007, 91014, 91010)]
    [ReturnsResultCodeRange(61003, 61004)]
    public override Task<Result<IDictionary<string, object?>>> Transform(
        IDictionary<string, object?> input,
        IGenericConfiguration configuration,
        ITransformContext context,
        CancellationToken cancellationToken = default)
    {
        if (configuration is not PipelineTransformConfiguration config)
        {
            return Task.FromResult<Result<IDictionary<string, object?>>>(Failure.From(EtlLog<CalculateTransformType>.WrongConfigurationType(context.Logger.ForOwner<CalculateTransformType>(), "Calculate", configuration.GetType().Name)));
        }

        if (config.Calculations.Count == 0)
        {
            return Task.FromResult<Result<IDictionary<string, object?>>>(Failure.From(EtlLog<CalculateTransformType>.CalculationParamsMissing(context.Logger.ForOwner<CalculateTransformType>(), config.Name)));
        }

        var output = new Dictionary<string, object?>(input, StringComparer.OrdinalIgnoreCase);

        // Ordering one calculation is a no-op, and this runs once per row, so the sort is skipped
        // rather than rebuilt for every record.
        foreach (var calc in config.Calculations.Count > 1
                     ? config.Calculations.OrderBy(c => c.ExecutionOrder)
                     : (IEnumerable<PipelineTransformCalculationConfiguration>)config.Calculations)
        {
            try
            {
                var evaluated = EvaluateExpression(calc, output, context);
                if (!evaluated.HasSucceeded(out var evaluatedValue))
                {
                    // The record fails as a whole, so the batch reports it and skips the record: a zero divisor never
                    // becomes an empty column.
                    return Task.FromResult(evaluated.PassUp<IDictionary<string, object?>>());
                }

                output[calc.OutputField] = evaluatedValue;
            }
            catch (Exception ex)
            {
                return Task.FromResult<Result<IDictionary<string, object?>>>(Failure.From(EtlLog<CalculateTransformType>.CalculationFailed(context.Logger.ForOwner<CalculateTransformType>(), ex, calc.OutputField)));
            }
        }

        return Task.FromResult(Result<IDictionary<string, object?>>.Succeeded(output));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(61003, 61004)]
    [ReturnsResultCodes(91007, 91010, 91014)]
    public override async Task<Result<IEnumerable<IDictionary<string, object?>>>> TransformBatch(
        IEnumerable<IDictionary<string, object?>> inputs,
        IGenericConfiguration configuration,
        ITransformContext context,
        CancellationToken cancellationToken = default)
    {
        if (configuration is not PipelineTransformConfiguration config)
        {
            return Failure.From(EtlLog<CalculateTransformType>.WrongConfigurationType(context.Logger.ForOwner<CalculateTransformType>(), "Calculate", configuration.GetType().Name));
        }

        if (config.Calculations.Count == 0)
        {
            return Failure.From(EtlLog<CalculateTransformType>.CalculationParamsMissing(context.Logger.ForOwner<CalculateTransformType>(), config.Name));
        }

        var results = new List<IDictionary<string, object?>>();
        foreach (var input in inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var transformResult = await Transform(input, config, context, cancellationToken).ConfigureAwait(false);
            if (transformResult.IsCancelled)
            {
                return transformResult.PassUp<IEnumerable<IDictionary<string, object?>>>();
            }

            if (!transformResult.HasSucceeded(out var transform))
            {
                context.ReportError(transformResult.WithoutValue(), input);
                continue;
            }

            results.Add(transform!);
        }

        return Result<IEnumerable<IDictionary<string, object?>>>.Succeeded(results);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(61003, 61004)]
    public override Result MapSpecToConfiguration(ITransformOperationSpec spec, IGenericConfiguration target, ILogger logger)
    {
        if (target is not PipelineTransformConfiguration config)
        {
            return Failure.From(EtlLog<CalculateTransformType>.WrongConfigurationType(logger.ForOwner<CalculateTransformType>(), spec.Name, target.GetType().Name));
        }

        if (spec.ComputedColumns.Count == 0)
        {
            return Failure.From(EtlLog<CalculateTransformType>.CalculationParamsMissing(logger.ForOwner<CalculateTransformType>(), spec.Name));
        }

        config.Calculations = spec.ComputedColumns
            .Select((calc, executionOrder) => new PipelineTransformCalculationConfiguration
            {
                Name = calc.OutputField,
                OutputField = calc.OutputField,
                Expression = calc.Formula,
                ExecutionOrder = executionOrder
            })
            .ToList();

        EtlLog<CalculateTransformType>.TransformSpecMapped(logger.ForOwner<CalculateTransformType>(), spec.Name, spec.OperationType);
        return Result.Succeeded();
    }


    /// <summary>
    /// Evaluates a simple expression against a record.
    /// Supports basic arithmetic (+, -, *, /) and field references.
    /// For complex expressions, use the CalculationEngine from context.
    /// A division whose divisor is zero returns a failed result (<see cref="EtlLog{T}.DivisionByZero"/>), never an empty value.
    /// </summary>
    [ReturnsResultCodes(91014)]
    private static Result<object?> EvaluateExpression(
        PipelineTransformCalculationConfiguration calculation,
        Dictionary<string, object?> record,
        ITransformContext context)
    {
        var expression = calculation.Expression;

        // Concatenation: "Field1 + ' ' + Field2"
        if (expression.Contains(" + ", StringComparison.Ordinal))
        {
            return (EvaluateConcatenation(expression, record)) is { } found ? Result<object?>.Succeeded(found) : Result<object?>.NoValue();
        }

        // Arithmetic operations: *, /, -
        if (TryEvaluateArithmetic(expression, MultiplicationSeparator, record, (a, b) => a * b, out var mulResult, out _))
        {
            return mulResult is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(mulResult);
        }

        if (TryEvaluateArithmetic(expression, DivisionSeparator, record, (a, b) => b != 0 ? a / b : (decimal?)null, out var divResult, out var zeroDivisor))
        {
            return divResult is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(divResult);
        }

        if (zeroDivisor)
        {
            // Why: both operands were present and the divisor was zero. There is no result to store, so this fails
            // with the expression text (field names and operators, never record values) instead of storing an empty value.
            return Failure.From(EtlLog<CalculateTransformType>.DivisionByZero(context.Logger.ForOwner<CalculateTransformType>(), calculation.OutputField, expression));
        }

        if (TryEvaluateArithmetic(expression, SubtractionSeparator, record, (a, b) => a - b, out var subResult, out _))
        {
            return subResult is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(subResult);
        }

        return (EvaluateLiteralOrFieldReference(expression, record)) is { } found2 ? Result<object?>.Succeeded(found2) : Result<object?>.NoValue();
    }

    private static string? EvaluateConcatenation(string expression, Dictionary<string, object?> record)
    {
        var parts = expression.Split(AdditionSeparator, StringSplitOptions.None);
        var result = "";
        foreach (var part in parts)
        {
            var trimmed = part.Trim();
            if (trimmed.AsSpan().StartsWith('\'') && trimmed.AsSpan().EndsWith('\''))
            {
                result += trimmed.Trim('\'');
            }
            else if (record.TryGetValue(trimmed, out var value))
            {
                result += value?.ToString() ?? string.Empty;
            }
        }
        return result;
    }

    private static bool TryEvaluateArithmetic(
        string expression,
        string[] separator,
        Dictionary<string, object?> record,
        Func<decimal, decimal, decimal?> operation,
        out object? result,
        out bool undefined)
    {
        result = null;
        undefined = false;
        var separatorString = separator[0];
        if (!expression.Contains(separatorString, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = expression.Split(separator, StringSplitOptions.None);
        if (parts.Length != 2)
        {
            return false;
        }

        var left = GetNumericValue(parts[0].Trim(), record);
        var right = GetNumericValue(parts[1].Trim(), record);
        if (left.HasValue && right.HasValue)
        {
            result = operation(left.Value, right.Value);

            // An operation answers null only when it is undefined for these operands (a zero divisor); the caller decides
            // what that means, so it is reported apart from "this expression is not this operation".
            undefined = result == null;
            return result != null;
        }

        return false;
    }

    private static object? EvaluateLiteralOrFieldReference(string expression, Dictionary<string, object?> record)
    {
        // Simple field reference
        if (record.TryGetValue(expression.Trim(), out var fieldValue))
        {
            return fieldValue;
        }

        // Literal value
        if (decimal.TryParse(expression, CultureInfo.InvariantCulture, out var numericLiteral))
        {
            return numericLiteral;
        }

        if (expression.AsSpan().StartsWith('\'') && expression.AsSpan().EndsWith('\''))
        {
            return expression.Trim('\'');
        }

        return null;
    }

    private static decimal? GetNumericValue(string fieldOrValue, Dictionary<string, object?> record)
    {
        if (decimal.TryParse(fieldOrValue, CultureInfo.InvariantCulture, out var literal))
        {
            return literal;
        }

        if (record.TryGetValue(fieldOrValue, out var value) && value != null)
        {
            if (value is decimal d) return d;
            if (value is double dbl) return DecimalValues.FromDouble(dbl);
            if (value is float f) return DecimalValues.FromSingle(f);
            if (value is int i) return i;
            if (value is long l) return l;
            if (decimal.TryParse(value.ToString(), CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }
}
