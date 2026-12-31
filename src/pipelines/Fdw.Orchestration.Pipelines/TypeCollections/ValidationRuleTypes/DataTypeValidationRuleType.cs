using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Orchestration.Pipelines.Abstractions.TypeCollections.ValidationRuleTypeOptions;
using Fdw.Orchestration.Pipelines.Results;
using Fdw.Orchestration.Pipelines.TypeCollections.ValidationData;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using ValidationRuleTypesCollection = Fdw.Orchestration.Pipelines.Abstractions.TypeCollections.ValidationRuleTypeOptions.ValidationRuleTypes;

namespace Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes;

/// <summary>
/// Validation rule that checks if values can be converted to a specified data type.
/// </summary>
[TypeOption(typeof(ValidationRuleTypesCollection), "DataType", RestrictToCurrentCompilation = true)]
public sealed class DataTypeValidationRuleType : ValidationRuleTypeBase
{
    private static readonly IReadOnlyList<string> ParameterNames = new[] { "DataType" };

    /// <summary>
    /// Initializes a new instance of the <see cref="DataTypeValidationRuleType"/> class.
    /// </summary>
    public DataTypeValidationRuleType()
        : base(
            name: "DataType",
            requiresFields: true,
            supportsMultipleFields: true,
            requiresParameters: true,
            requiredParameterNames: ParameterNames)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21000)]
    public override Task<Result<ValidationRuleResult>> Validate(
        IReadOnlyDictionary<string, object?> record,
        IReadOnlyList<string> fields,
        IReadOnlyDictionary<string, object?> parameters,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);

        if (!parameters.TryGetValue("DataType", out var dataTypeObj) || dataTypeObj is not string dataType)
        {
            return Task.FromResult<Result<ValidationRuleResult>>(
                Failure.From(PipelineResultCodes.ByName("DataTypeParameterRequired"), logger));
        }

        foreach (var field in fields)
        {
            if (record.TryGetValue(field, out var value) && value != null)
            {
                var isValid = ValidateDataType(value, dataType);
                if (!isValid)
                {
                    errors[field] = $"Field '{field}' value cannot be converted to {dataType}";
                }
            }
        }

        if (errors.Count > 0)
        {
            return Task.FromResult<Result<ValidationRuleResult>>(
                Result<ValidationRuleResult>.Succeeded(ValidationRuleResult.Failure("DataType validation failed", errors)));
        }

        return Task.FromResult<Result<ValidationRuleResult>>(
            Result<ValidationRuleResult>.Succeeded(ValidationRuleResult.Success()));
    }

    private static bool ValidateDataType(object value, string dataType)
    {
        var stringValue = value.ToString();
        if (stringValue == null)
            return false;

        return ValidationDataKinds.ByWord(dataType) is { } kind && kind.Accepts(stringValue);
    }
}
