using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Orchestration.Pipelines.Abstractions.TypeCollections.ValidationRuleTypeOptions;
using Fdw.Orchestration.Pipelines.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using ValidationRuleTypesCollection = Fdw.Orchestration.Pipelines.Abstractions.TypeCollections.ValidationRuleTypeOptions.ValidationRuleTypes;

namespace Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes;

/// <summary>
/// Validation rule for custom validation logic.
/// </summary>
/// <remarks>
/// Custom validation allows users to provide their own validation logic
/// via a delegate or expression in the parameters.
/// </remarks>
[TypeOption(typeof(ValidationRuleTypesCollection), "Custom", RestrictToCurrentCompilation = true)]
public sealed class CustomValidationRuleType : ValidationRuleTypeBase
{
    private static readonly IReadOnlyList<string> ParameterNames = new[] { "Validator" };

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomValidationRuleType"/> class.
    /// </summary>
    public CustomValidationRuleType()
        : base(
            name: "Custom",
            requiresFields: false,
            supportsMultipleFields: true,
            requiresParameters: true,
            requiredParameterNames: ParameterNames)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(21002, 21003)]
    public override Task<Result<ValidationRuleResult>> Validate(
        IReadOnlyDictionary<string, object?> record,
        IReadOnlyList<string> fields,
        IReadOnlyDictionary<string, object?> parameters,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (!parameters.TryGetValue("Validator", out var validatorObj))
        {
            return Task.FromResult<Result<ValidationRuleResult>>(
                Failure.From(PipelineResultCodes.ByName("ValidatorParameterRequired"), logger));
        }

        // Support different validator types
        if (validatorObj is Func<IReadOnlyDictionary<string, object?>, ValidationRuleResult> syncValidator)
        {
            var result = syncValidator(record);
            return Task.FromResult<Result<ValidationRuleResult>>(
                Result<ValidationRuleResult>.Succeeded(result));
        }

        if (validatorObj is Func<IReadOnlyDictionary<string, object?>, Task<ValidationRuleResult>> asyncValidator)
        {
            return ExecuteAsyncValidator(asyncValidator, record, cancellationToken);
        }

        return Task.FromResult<Result<ValidationRuleResult>>(
            Failure.From(PipelineResultCodes.ByName("InvalidValidatorType"), logger));
    }

    [ReturnsResultCodes]
    private static async Task<Result<ValidationRuleResult>> ExecuteAsyncValidator(
        Func<IReadOnlyDictionary<string, object?>, Task<ValidationRuleResult>> validator,
        IReadOnlyDictionary<string, object?> record,
        CancellationToken cancellationToken)
    {
        var result = await validator(record).WaitAsync(cancellationToken).ConfigureAwait(false);
        return Result<ValidationRuleResult>.Succeeded(result);
    }
}
