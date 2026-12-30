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
/// Allocates a total in proportion to a part of a whole: (Part / Whole) * Total.
/// Returns a failure result when the whole is zero.
/// </summary>
/// <remarks>
/// Why a single operation rather than chaining Divide then Multiply: the two-step form stores the
/// intermediate ratio under its own step alias, which makes the configuration read as arithmetic
/// rather than as an allocation, and puts a rounding boundary between the divide and the multiply.
/// Evaluating it in one step keeps full decimal precision through the division and names the intent.
/// </remarks>
[TypeOption(typeof(CalculationOperationTypes), "ProportionalAllocation")]
[ExcludeFromCodeCoverage]
public sealed class ProportionalAllocationOperation : CalculationOperationBase
{
    private readonly ILogger<ProportionalAllocationOperation> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProportionalAllocationOperation"/> class.
    /// </summary>
    public ProportionalAllocationOperation()
        : base(name: "ProportionalAllocation", category: "Arithmetic", description: "Allocates a total in proportion to a part of a whole ((Part / Whole) * Total)")
    {
        _logger = NullLogger<ProportionalAllocationOperation>.Instance;
        Parameters =
        [
            new OperationParameterDefinition { Name = "Part", Kind = "Field", IsRequired = true, DisplayName = "Part", HelpText = "The share being allocated for" },
            new OperationParameterDefinition { Name = "Whole", Kind = "Field", IsRequired = true, DisplayName = "Whole", HelpText = "The total the part is a share of" },
            new OperationParameterDefinition { Name = "Total", Kind = "Field", IsRequired = true, DisplayName = "Total to allocate", HelpText = "The amount being distributed" }
        ];
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(91006, 91007)]
    public override Task<Result<object>> Calculate(
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken = default)
    {
        CalculationOperationLog<ProportionalAllocationOperation>.OperationExecutionStarted(_logger, Name, Category);

        try
        {
            var whole = DecimalValues.From(parameters["Whole"]);

            if (whole == 0m)
            {
                return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<ProportionalAllocationOperation>.DivisionByZero(_logger, Name, "Part / Whole")));
            }

            var result = DecimalValues.From(parameters["Part"])
                / whole
                * DecimalValues.From(parameters["Total"]);

            CalculationOperationLog<ProportionalAllocationOperation>.OperationExecutionSucceeded(_logger, Name);
            return Task.FromResult(Result<object>.Succeeded(result));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<ProportionalAllocationOperation>.OperationExecutionFailed(_logger, ex, Name)));
        }
    }
}
