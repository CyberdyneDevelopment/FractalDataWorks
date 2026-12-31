using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Calculations.Operations.Aggregate;

/// <summary>
/// Computes the maximum value from a set of field values, optionally grouped by one or more fields.
/// </summary>
[TypeOption(typeof(CalculationOperationTypes), "Max")]
[ExcludeFromCodeCoverage]
public sealed class MaxOperation : CalculationOperationBase
{
    private readonly ILogger<MaxOperation> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MaxOperation"/> class.
    /// </summary>
    public MaxOperation()
        : base(name: "Max", category: "Aggregate", description: "Computes the maximum value from a set of values")
    {
        _logger = NullLogger<MaxOperation>.Instance;
        Parameters =
        [
            new OperationParameterDefinition { Name = "Values", Kind = "Field", IsRequired = true, DisplayName = "Values Field", HelpText = "The field containing numeric values to find the maximum of" },
            new OperationParameterDefinition { Name = "GroupBy", Kind = "FieldArray", IsRequired = false, DisplayName = "Group By Fields", HelpText = "Optional fields to group the aggregation by" }
        ];
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21004, 91006)]
    public override Task<Result<object>> Calculate(
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken = default)
    {
        CalculationOperationLog<MaxOperation>.OperationExecutionStarted(_logger, Name, Category);

        try
        {
            if (parameters["Values"] is not IEnumerable<object> values)
            {
                return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<MaxOperation>.ParameterTypeMismatch(_logger, "Values", Name, "IEnumerable<object>")));
            }

            var decimalValues = values
                .Select(v => DecimalValues.From(v))
                .ToList();

            CalculationOperationLog<MaxOperation>.AggregateProcessing(_logger, Name, decimalValues.Count);

            if (decimalValues.Count == 0)
            {
                CalculationOperationLog<MaxOperation>.AggregateEmptyValues(_logger, Name);
                return Task.FromResult(Result<object>.Succeeded((object)0m));
            }

            var result = decimalValues.Max();

            CalculationOperationLog<MaxOperation>.OperationExecutionSucceeded(_logger, Name);
            return Task.FromResult(Result<object>.Succeeded((object)result));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<MaxOperation>.OperationExecutionFailed(_logger, ex, Name)));
        }
    }
}
