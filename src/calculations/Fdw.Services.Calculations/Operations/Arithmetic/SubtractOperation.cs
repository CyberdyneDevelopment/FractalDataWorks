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

namespace Fdw.Services.Calculations.Operations.Arithmetic;

/// <summary>
/// Subtracts the right field value from the left (left - right).
/// </summary>
[TypeOption(typeof(CalculationOperationTypes), "Subtract")]
[ExcludeFromCodeCoverage]
public sealed class SubtractOperation : CalculationOperationBase
{
    private readonly ILogger<SubtractOperation> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubtractOperation"/> class.
    /// </summary>
    public SubtractOperation()
        : base(name: "Subtract", category: "Arithmetic", description: "Subtracts the right value from the left (left - right)")
    {
        _logger = NullLogger<SubtractOperation>.Instance;
        Parameters =
        [
            new OperationParameterDefinition { Name = "Left", Kind = "Field", IsRequired = true, DisplayName = "Left Operand", HelpText = "The left-hand field value" },
            new OperationParameterDefinition { Name = "Right", Kind = "Field", IsRequired = true, DisplayName = "Right Operand", HelpText = "The right-hand field value" }
        ];
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91006)]
    public override Task<Result<object>> Calculate(
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken = default)
    {
        CalculationOperationLog<SubtractOperation>.OperationExecutionStarted(_logger, Name, Category);

        try
        {
            var left = DecimalValues.From(parameters["Left"]);
            var right = DecimalValues.From(parameters["Right"]);
            var result = left - right;

            CalculationOperationLog<SubtractOperation>.OperationExecutionSucceeded(_logger, Name);
            return Task.FromResult(Result<object>.Succeeded(result));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<SubtractOperation>.OperationExecutionFailed(_logger, ex, Name)));
        }
    }
}
