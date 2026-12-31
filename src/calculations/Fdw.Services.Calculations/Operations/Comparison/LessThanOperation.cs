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

namespace Fdw.Services.Calculations.Operations.Comparison;

/// <summary>
/// Compares whether the left field value is less than the right scalar value.
/// Returns <see langword="true"/> or <see langword="false"/> as the result.
/// </summary>
[TypeOption(typeof(CalculationOperationTypes), "LessThan")]
[ExcludeFromCodeCoverage]
public sealed class LessThanOperation : CalculationOperationBase
{
    private readonly ILogger<LessThanOperation> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LessThanOperation"/> class.
    /// </summary>
    public LessThanOperation()
        : base(name: "LessThan", category: "Comparison", description: "Returns true if the left value is less than the right value")
    {
        _logger = NullLogger<LessThanOperation>.Instance;
        Parameters =
        [
            new OperationParameterDefinition { Name = "Left", Kind = "Field", IsRequired = true, DisplayName = "Left Operand", HelpText = "The field value to compare" },
            new OperationParameterDefinition { Name = "Right", Kind = "Scalar", IsRequired = true, DisplayName = "Right Operand", HelpText = "The scalar threshold value" }
        ];
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91006)]
    public override Task<Result<object>> Calculate(
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken = default)
    {
        CalculationOperationLog<LessThanOperation>.OperationExecutionStarted(_logger, Name, Category);

        try
        {
            var left = DecimalValues.From(parameters["Left"]);
            var right = DecimalValues.From(parameters["Right"]);
            var result = left < right;

            CalculationOperationLog<LessThanOperation>.OperationExecutionSucceeded(_logger, Name);
            return Task.FromResult(Result<object>.Succeeded(result));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<LessThanOperation>.OperationExecutionFailed(_logger, ex, Name)));
        }
    }
}
