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
/// Reverses the sign of a single value (-value).
/// </summary>
/// <remarks>
/// Why a first-class operation rather than Multiply-by-minus-one: a negation expressed as a
/// multiply requires a literal operand carrying "-1", which reads as a magic number in the stored
/// configuration and gives a reviewer nothing to recognise. A named unary operation states the
/// intent in the configuration itself.
/// </remarks>
[TypeOption(typeof(CalculationOperationTypes), "Negate")]
[ExcludeFromCodeCoverage]
public sealed class NegateOperation : CalculationOperationBase
{
    private readonly ILogger<NegateOperation> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="NegateOperation"/> class.
    /// </summary>
    public NegateOperation()
        : base(name: "Negate", category: "Arithmetic", description: "Reverses the sign of a value (-value)")
    {
        _logger = NullLogger<NegateOperation>.Instance;
        Parameters =
        [
            new OperationParameterDefinition { Name = "Value", Kind = "Field", IsRequired = true, DisplayName = "Value", HelpText = "The value whose sign is reversed" }
        ];
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91006)]
    public override Task<Result<object>> Calculate(
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken = default)
    {
        CalculationOperationLog<NegateOperation>.OperationExecutionStarted(_logger, Name, Category);

        try
        {
            var result = -DecimalValues.From(parameters["Value"]);

            CalculationOperationLog<NegateOperation>.OperationExecutionSucceeded(_logger, Name);
            return Task.FromResult(Result<object>.Succeeded(result));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<NegateOperation>.OperationExecutionFailed(_logger, ex, Name)));
        }
    }
}
