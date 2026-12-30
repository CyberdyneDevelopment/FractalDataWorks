using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Calculations.Operations.Aggregate;

/// <summary>
/// Counts the number of values in a field, optionally grouped by one or more fields.
/// </summary>
[TypeOption(typeof(CalculationOperationTypes), "Count")]
[ExcludeFromCodeCoverage]
public sealed class CountOperation : CalculationOperationBase
{
    private readonly ILogger<CountOperation> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CountOperation"/> class.
    /// </summary>
    public CountOperation()
        : base(name: "Count", category: "Aggregate", description: "Counts the number of values in a field")
    {
        _logger = NullLogger<CountOperation>.Instance;
        Parameters =
        [
            new OperationParameterDefinition { Name = "Values", Kind = "Field", IsRequired = true, DisplayName = "Values Field", HelpText = "The field containing values to count" },
            new OperationParameterDefinition { Name = "GroupBy", Kind = "FieldArray", IsRequired = false, DisplayName = "Group By Fields", HelpText = "Optional fields to group the count by" }
        ];
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21004, 91006)]
    public override Task<Result<object>> Calculate(
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken = default)
    {
        CalculationOperationLog<CountOperation>.OperationExecutionStarted(_logger, Name, Category);

        try
        {
            if (parameters["Values"] is not IEnumerable<object> values)
            {
                return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<CountOperation>.ParameterTypeMismatch(_logger, "Values", Name, "IEnumerable<object>")));
            }

            var count = values.Count();

            CalculationOperationLog<CountOperation>.AggregateProcessing(_logger, Name, count);
            CalculationOperationLog<CountOperation>.OperationExecutionSucceeded(_logger, Name);
            return Task.FromResult(Result<object>.Succeeded((object)count));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<CountOperation>.OperationExecutionFailed(_logger, ex, Name)));
        }
    }
}
