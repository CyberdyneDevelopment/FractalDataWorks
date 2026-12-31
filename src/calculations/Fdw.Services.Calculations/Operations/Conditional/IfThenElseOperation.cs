using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Calculations.Operations.Conditional;

/// <summary>
/// Evaluates a boolean condition field and returns the ThenValue when truthy or
/// the ElseValue when falsy. Equivalent to SQL <c>CASE WHEN condition THEN ... ELSE ... END</c>.
/// </summary>
[TypeOption(typeof(CalculationOperationTypes), "IfThenElse")]
[ExcludeFromCodeCoverage]
public sealed class IfThenElseOperation : CalculationOperationBase
{
    private readonly ILogger<IfThenElseOperation> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="IfThenElseOperation"/> class.
    /// </summary>
    public IfThenElseOperation()
        : base(name: "IfThenElse", category: "Conditional", description: "Returns ThenValue when condition is true, ElseValue otherwise")
    {
        _logger = NullLogger<IfThenElseOperation>.Instance;
        Parameters =
        [
            new OperationParameterDefinition { Name = "Condition", Kind = "Field", IsRequired = true, DisplayName = "Condition", HelpText = "A boolean field value to evaluate" },
            new OperationParameterDefinition { Name = "ThenValue", Kind = "Scalar", IsRequired = true, DisplayName = "Then Value", HelpText = "The value to return when the condition is true" },
            new OperationParameterDefinition { Name = "ElseValue", Kind = "Scalar", IsRequired = true, DisplayName = "Else Value", HelpText = "The value to return when the condition is false" }
        ];
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91006)]
    public override Task<Result<object>> Calculate(
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken = default)
    {
        CalculationOperationLog<IfThenElseOperation>.OperationExecutionStarted(_logger, Name, Category);

        try
        {
            CalculationOperationLog<IfThenElseOperation>.ConditionalEvaluating(_logger, Name);

            var conditionValue = parameters["Condition"];
            var isTruthy = IsTruthy(conditionValue);

            var branch = isTruthy ? "Then" : "Else";
            CalculationOperationLog<IfThenElseOperation>.ConditionalResolved(_logger, Name, branch);

            var result = isTruthy ? parameters["ThenValue"] : parameters["ElseValue"];

            CalculationOperationLog<IfThenElseOperation>.OperationExecutionSucceeded(_logger, Name);
            // A branch whose value is null answers a None, never a success forced over nothing (FDW-8862).
            return Task.FromResult(result is null ? Result<object>.NoValue() : Result<object>.Succeeded(result));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<IfThenElseOperation>.OperationExecutionFailed(_logger, ex, Name)));
        }
    }

    private static bool IsTruthy(object? value)
    {
        if (value is null)
        {
            return false;
        }

        if (value is bool b)
        {
            return b;
        }

        if (value is string s)
        {
            return !string.IsNullOrWhiteSpace(s)
                && !string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(s, "0", StringComparison.Ordinal);
        }

        try
        {
            return DecimalValues.From(value) != 0m;
        }
        catch (FormatException ex)
        {
            _ = ex;
            return true;
        }
        catch (OverflowException ex)
        {
            _ = ex;
            return true;
        }
        catch (InvalidCastException ex)
        {
            _ = ex;
            return true;
        }
    }
}
