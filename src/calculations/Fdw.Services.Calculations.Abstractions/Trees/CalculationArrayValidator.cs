using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.CalculationNodeOptions;
using Fdw.Services.Calculations.Abstractions.TreeResultCodes;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Abstractions.Trees;

/// <summary>
/// Checks a calculation array before anything is compiled: the shape of the list, every node's operator, arity, members
/// and operand types, the order of the references, and the stated limits.
/// </summary>
/// <remarks>
/// Why one validator for the builder, the compiler and the save-time check: a tree that passes here compiles, so a refusal
/// is always a coded result at build or save time and never a surprise on a record.
/// </remarks>
public static class CalculationArrayValidator
{
    // An operator that states no operand type takes any number, empty or not; a Field under it is read as a possibly empty number.
    private static readonly Type AnyNumber = typeof(decimal?);

    /// <summary>Validates an array against stated limits.</summary>
    /// <param name="array">The array.</param>
    /// <param name="limits">The stated limits.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result Validate(CalculationArrayDefinition array, CalculationLimits limits, ILogger logger) =>
        Validate(array, limits, logger, allowDateTimeResults: false);

    /// <summary>Validates an array against stated limits, saying whether a result may be a date-time.</summary>
    /// <param name="array">The array.</param>
    /// <param name="limits">The stated limits.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="allowDateTimeResults">
    /// True when the caller reads a date or date-time result back through the result's value kind. A caller written before dates and
    /// date-times existed reads every result as a number, so it passes false and a tree whose result is a date or date-time is refused.
    /// </param>
    /// <returns>Success, or the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result Validate(CalculationArrayDefinition array, CalculationLimits limits, ILogger logger, bool allowDateTimeResults)
    {
        var shape = CheckShape(array, limits, logger);
        if (!shape.IsSuccess)
        {
            return shape;
        }

        var context = new CalculationValidationContext(limits, logger);
        foreach (var result in array.Results)
        {
            var outcome = CheckResult(result, context, allowDateTimeResults);
            if (!outcome.IsSuccess)
            {
                return outcome;
            }
        }

        return CheckShadowing(context);
    }

    /// <summary>Validates an array that may have date-time results and says what kind of value each of its results is.</summary>
    /// <param name="array">The array.</param>
    /// <param name="limits">The stated limits.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The kind of every result by name, kept or not, or the first refusal.</returns>
    /// <remarks>
    /// Why it validates and does not compile: a caller that lists many calculations needs only what each yields, and the validator
    /// already knows the type of every result as it checks the tree.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<IReadOnlyDictionary<string, ICalculationValueKind>> ResultKinds(
        CalculationArrayDefinition array, CalculationLimits limits, ILogger logger)
    {
        var shape = CheckShape(array, limits, logger);
        if (!shape.IsSuccess)
        {
            return shape.PassUp<IReadOnlyDictionary<string, ICalculationValueKind>>();
        }

        var context = new CalculationValidationContext(limits, logger);
        var kinds = new Dictionary<string, ICalculationValueKind>(StringComparer.Ordinal);
        foreach (var result in array.Results)
        {
            var outcome = CheckResult(result, context, allowDateTimeResults: true);
            if (!outcome.IsSuccess)
            {
                return outcome.PassUp<IReadOnlyDictionary<string, ICalculationValueKind>>();
            }

            kinds[result.Name] = CalculationValueKinds.OfClrType(context.TypeOf(result.Name)!);
        }

        var shadowing = CheckShadowing(context);
        return !shadowing.IsSuccess
            ? shadowing.PassUp<IReadOnlyDictionary<string, ICalculationValueKind>>()
            : Result<IReadOnlyDictionary<string, ICalculationValueKind>>.Succeeded(kinds);
    }

    [ReturnsResultCodes(22015, 22017, 22019)]
    private static Result CheckShape(CalculationArrayDefinition array, CalculationLimits limits, ILogger logger)
    {
        if (limits.MaxResults < 1 || limits.MaxNodes < 1 || limits.MaxDepth < 1)
        {
            return ListInvalid("the limits must each be positive and stated", logger);
        }

        if (array.Results.Count == 0)
        {
            return ListInvalid($"array '{array.Name}' has no results", logger);
        }

        if (array.Results.Count > limits.MaxResults)
        {
            return Failure.From(CalculationTreeResultCodes.ByName("LimitExceeded"),
                logger, ResultDetails.Create("node", array.Name, "reason", $"the array has {array.Results.Count} results; the limit is {limits.MaxResults}"));
        }

        return CheckNames(array, logger);
    }

    [ReturnsResultCodes(22015, 22019)]
    private static Result CheckNames(CalculationArrayDefinition array, ILogger logger)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var result in array.Results)
        {
            if (string.IsNullOrWhiteSpace(result.Name))
            {
                return ListInvalid($"array '{array.Name}' has a result without a name", logger);
            }

            if (!seen.Add(result.Name))
            {
                return Failure.From(CalculationTreeResultCodes.ByName("DuplicateResultName"),
                    logger, ResultDetails.Create("node", result.Name, "reason", $"'{result.Name}' is defined twice"));
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result CheckResult(CalculationResultDefinition result, CalculationValidationContext context, bool allowDateTimeResults)
    {
        var type = CheckNode(result.Expression, typeof(decimal), 1, context);
        if (!type.HasSucceeded(out var typeValue))
        {
            return type.PassUp();
        }

        var actual = typeValue!;
        var moment = CalculationCoercion.IsMoment(actual);
        if (!CalculationCoercion.IsNumber(actual) && !(moment && allowDateTimeResults))
        {
            var allowed = allowDateTimeResults ? "a number, a date or a date-time" : "a number";
            return Mismatch(result.Expression, $"result '{result.Name}' must be {allowed}, not {Describe(actual)}", context.Logger);
        }

        context.Define(result.Name, moment ? actual : typeof(decimal));
        return Result.Succeeded();
    }

    private static string Describe(Type type) =>
        CalculationCoercion.IsDate(type) ? "a date"
        : CalculationCoercion.IsDateTime(type) ? "a date-time"
        : CalculationCoercion.IsNumber(type) ? "a number"
        : "a condition";

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<Type> CheckNode(CalculationNode node, Type expected, int depth, CalculationValidationContext context)
    {
        var limit = context.Enter(node, depth);
        if (!limit.IsSuccess)
        {
            return limit.PassUp<Type>();
        }

        var option = CalculationNodeTypes.ByName(node.Op);
        if (ReferenceEquals(option, CalculationNodeTypes.NotFound))
        {
            return Failure.From(CalculationTreeResultCodes.ByName("NodeOperatorUnknown"),
                context.Logger, ResultDetails.Create("node", node.Describe(), "reason", $"'{node.Op}' is not a calculation operator"));
        }

        var structure = CheckStructure(option, node, context);
        return !structure.IsSuccess
            ? structure.PassUp<Type>()
            : CheckOperands(option, node, expected, depth, context);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result CheckStructure(ICalculationNodeType option, CalculationNode node, CalculationValidationContext context)
    {
        var count = node.Operands.Count;
        if (count < option.MinOperands || (option.MaxOperands >= 0 && count > option.MaxOperands))
        {
            return Failure.From(CalculationTreeResultCodes.ByName("NodeArityInvalid"),
                context.Logger, ResultDetails.Create("node", node.Describe(), "reason", $"{node.Op} takes {Arity(option)} operand(s), not {count}"));
        }

        return option.Check(node, context);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<Type> CheckOperands(
        ICalculationNodeType option, CalculationNode node, Type expected, int depth, CalculationValidationContext context)
    {
        var types = new List<Type>(node.Operands.Count);
        for (var i = 0; i < node.Operands.Count; i++)
        {
            var required = option.OperandType(i);
            var child = CheckNode(node.Operands[i], required is null ? AnyNumber : required, depth + 1, context);
            if (!child.HasSucceeded(out var childValue))
            {
                return child;
            }

            var compatible = required is null ? CalculationCoercion.IsNumber(childValue!) : CalculationCoercion.CanCoerce(childValue!, required);
            if (!compatible)
            {
                // An operator that states no operand type takes any number, so that is what the operand was expected to be.
                var expectedWord = required is null ? "a number" : Describe(required);
                return Mismatch(
                    node.Operands[i],
                    $"operand {i + 1} of {node.Describe()} must be {expectedWord}, not {Describe(childValue!)}",
                    context.Logger)
                    .PassUp<Type>();
            }

            types.Add(childValue!);
        }

        return Result<Type>.Succeeded(option.ResultType(node, expected, types));
    }

    [ReturnsResultCodes(22016)]
    private static Result CheckShadowing(CalculationValidationContext context)
    {
        foreach (var name in context.Defined)
        {
            if (context.HasField(name))
            {
                return Failure.From(CalculationTreeResultCodes.ByName("ResultShadowsField"),
                    context.Logger, ResultDetails.Create("node", name, "reason", $"result '{name}' has the name of an input field the array reads"));
            }
        }

        return Result.Succeeded();
    }

    private static string Arity(ICalculationNodeType option) =>
        option.MaxOperands < 0 ? $"at least {option.MinOperands}"
        : option.MinOperands == option.MaxOperands ? option.MinOperands.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : $"{option.MinOperands} to {option.MaxOperands}";

    [ReturnsResultCodes(22019)]
    private static Result ListInvalid(string reason, ILogger logger) =>
        Failure.From(CalculationTreeResultCodes.ByName("ResultListInvalid"),
            logger, ResultDetails.Create("node", "array", "reason", reason));

    [ReturnsResultCodes(22013)]
    private static Result Mismatch(CalculationNode node, string reason, ILogger logger) =>
        Failure.From(CalculationTreeResultCodes.ByName("OperandTypeMismatch"),
            logger, ResultDetails.Create("node", node.Describe(), "reason", reason));
}
