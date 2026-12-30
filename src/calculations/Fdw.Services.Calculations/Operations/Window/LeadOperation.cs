using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Calculations.Operations.Window;

/// <summary>
/// Accesses a field value from a subsequent row within a partition.
/// Equivalent to SQL <c>LEAD(field, offset) OVER (PARTITION BY ... ORDER BY ...)</c>.
/// </summary>
[TypeOption(typeof(CalculationOperationTypes), "Lead")]
[ExcludeFromCodeCoverage]
public sealed class LeadOperation : CalculationOperationBase
{
    private readonly ILogger<LeadOperation> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LeadOperation"/> class.
    /// </summary>
    public LeadOperation()
        : base(name: "Lead", category: "Window", description: "Accesses a field value from a subsequent row within a partition")
    {
        _logger = NullLogger<LeadOperation>.Instance;
        Parameters =
        [
            new OperationParameterDefinition { Name = "Field", Kind = "Field", IsRequired = true, DisplayName = "Value Field", HelpText = "The field to look ahead on" },
            new OperationParameterDefinition { Name = "Offset", Kind = "Scalar", IsRequired = true, DisplayName = "Offset", HelpText = "Number of rows to look ahead (default 1)" },
            new OperationParameterDefinition { Name = "PartitionBy", Kind = "FieldArray", IsRequired = false, DisplayName = "Partition By", HelpText = "Optional fields to partition the window by" },
            new OperationParameterDefinition { Name = "OrderBy", Kind = "FieldArray", IsRequired = true, DisplayName = "Order By", HelpText = "Fields that define the ordering within each partition" }
        ];
    }

    /// <inheritdoc />
    [ReturnsResultCodes(91006)]
    public override Task<Result<object>> Calculate(
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken = default)
    {
        CalculationOperationLog<LeadOperation>.OperationExecutionStarted(_logger, Name, Category);

        try
        {
            var field = parameters["Field"]?.ToString() ?? string.Empty;
            var offset = Convert.ToInt32(parameters["Offset"], CultureInfo.InvariantCulture);
            var partitionFields = parameters.TryGetValue("PartitionBy", out var pb) && pb is IEnumerable<string> pf
                ? pf.ToList()
                : [];
            var orderFields = parameters.TryGetValue("OrderBy", out var ob) && ob is IEnumerable<string> of
                ? of.ToList()
                : [];

            CalculationOperationLog<LeadOperation>.WindowOperationStarted(_logger, Name, partitionFields.Count, orderFields.Count);

            var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                ["Function"] = "Lead",
                ["Field"] = field,
                ["Offset"] = offset,
                ["PartitionBy"] = partitionFields,
                ["OrderBy"] = orderFields
            };

            CalculationOperationLog<LeadOperation>.OperationExecutionSucceeded(_logger, Name);
            return Task.FromResult(Result<object>.Succeeded((object)result));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Result<object>>(Failure.From(CalculationOperationLog<LeadOperation>.OperationExecutionFailed(_logger, ex, Name)));
        }
    }
}
