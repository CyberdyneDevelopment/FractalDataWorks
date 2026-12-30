using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Fires when retry count exceeds threshold.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationConditionTypes), "RetryThreshold", RestrictToCurrentCompilation = true)]
public sealed class RetryThresholdCondition : NotificationConditionTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RetryThresholdCondition"/> class.
    /// </summary>
    public RetryThresholdCondition()
        : base("RetryThreshold", "replay", "Warning")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21000)]
    public override Result<bool> Evaluate(NotificationContext context, ILogger logger)
    {
        if (context.Threshold is null)
        {
            return Failure.From(NotificationConditionResultCodes.ByName("ConditionSettingMissing"),
                logger, ResultDetails.Create("Rule", Name, "Setting", "threshold"));
        }

        var result = context.RetryCount >= context.Threshold.Value;
        return Result<bool>.Succeeded(context.IsNegated ? !result : result);
    }
}
