using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Fires after N consecutive failures.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationConditionTypes), "ConsecutiveFailures", RestrictToCurrentCompilation = true)]
public sealed class ConsecutiveFailuresCondition : NotificationConditionTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConsecutiveFailuresCondition"/> class.
    /// </summary>
    public ConsecutiveFailuresCondition()
        : base("ConsecutiveFailures", "error_outline", "Error")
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

        var result = context.ConsecutiveFailures >= context.Threshold.Value;
        return Result<bool>.Succeeded(context.IsNegated ? !result : result);
    }
}
