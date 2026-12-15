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
    public override IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)
    {
        if (string.IsNullOrEmpty(context.Value))
        {
            return GenericResult<bool>.Failure(
                NotificationConditionResultCodes.ByName("ConditionSettingMissing"),
                logger,
                ResultDetails.Create("Rule", Name, "Setting", "expected status"));
        }

        if (string.IsNullOrEmpty(context.ExecutionStatus))
        {
            return GenericResult<bool>.Failure(
                NotificationConditionResultCodes.ByName("ConditionObservedValueMissing"),
                logger,
                ResultDetails.Create("Rule", Name, "Value", "execution status"));
        }

        var result = string.Equals(context.ExecutionStatus, context.Value, StringComparison.OrdinalIgnoreCase);
        return GenericResult<bool>.Success(context.IsNegated ? !result : result);
    }
}
