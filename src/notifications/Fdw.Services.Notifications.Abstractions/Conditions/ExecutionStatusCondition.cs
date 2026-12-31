using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Fires on specific execution status (Failed, Succeeded, etc.).
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationConditionTypes), "ExecutionStatus", RestrictToCurrentCompilation = true)]
public sealed class ExecutionStatusCondition : NotificationConditionTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExecutionStatusCondition"/> class.
    /// </summary>
    public ExecutionStatusCondition()
        : base("ExecutionStatus", "flag", "Info")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    [ReturnsResultCodeRange(21000, 21001)]
    public override Result<bool> Evaluate(NotificationContext context, ILogger logger)
    {
        if (string.IsNullOrEmpty(context.Value))
        {
            return Failure.From(NotificationConditionResultCodes.ByName("ConditionSettingMissing"),
                logger, ResultDetails.Create("Rule", Name, "Setting", "expected status"));
        }

        if (string.IsNullOrEmpty(context.ExecutionStatus))
        {
            return Failure.From(NotificationConditionResultCodes.ByName("ConditionObservedValueMissing"),
                logger, ResultDetails.Create("Rule", Name, "Value", "execution status"));
        }

        var result = string.Equals(context.ExecutionStatus, context.Value, StringComparison.OrdinalIgnoreCase);
        return Result<bool>.Succeeded(context.IsNegated ? !result : result);
    }
}
