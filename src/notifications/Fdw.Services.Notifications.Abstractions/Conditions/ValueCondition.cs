using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Fires based on field value comparison.
/// </summary>
/// <remarks>
/// The operator is an option of <see cref="NotificationValueOperators"/>, found by its exact name, and the option compares the values. An operator
/// the collection does not hold and a missing input are refused; negating the rule never turns a refusal into an answer.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationConditionTypes), "ValueCondition", RestrictToCurrentCompilation = true)]
public sealed class ValueCondition : NotificationConditionTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ValueCondition"/> class.
    /// </summary>
    public ValueCondition()
        : base("ValueCondition", "compare", "Primary")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<bool> Evaluate(NotificationContext context, ILogger logger)
    {
        if (context.Operator is not { Length: > 0 } operatorName)
        {
            return Failure.From(NotificationConditionResultCodes.ByName("ConditionSettingMissing"),
                logger, ResultDetails.Create("Rule", Name, "Setting", "operator"));
        }

        if (context.Value is null)
        {
            return Failure.From(NotificationConditionResultCodes.ByName("ConditionSettingMissing"),
                logger, ResultDetails.Create("Rule", Name, "Setting", "comparison value"));
        }

        if (context.ActualValue is null)
        {
            return Failure.From(NotificationConditionResultCodes.ByName("ConditionObservedValueMissing"),
                logger, ResultDetails.Create("Rule", Name, "Value", "actual value"));
        }

        var chosen = NotificationValueOperators.ByName(operatorName);
        if (ReferenceEquals(chosen, NotificationValueOperators.NotFound))
        {
            return Failure.From(NotificationConditionResultCodes.ByName("ConditionOperatorUnknown"),
                logger, ResultDetails.Create("Rule", Name, "Operator", operatorName));
        }

        var answer = chosen.Compare(Name, context.ActualValue, context.Value, logger);
        return answer.HasSucceeded(out var answerValue) && context.IsNegated ? Result<bool>.Succeeded(!answerValue) : answer;
    }
}
