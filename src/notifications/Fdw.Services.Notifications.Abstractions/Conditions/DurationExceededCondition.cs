using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Fires if execution exceeds expected duration.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationConditionTypes), "DurationExceeded", RestrictToCurrentCompilation = true)]
public sealed class DurationExceededCondition : NotificationConditionTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DurationExceededCondition"/> class.
    /// </summary>
    public DurationExceededCondition()
        : base("DurationExceeded", "timer_off", "Warning")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21000)]
    public override Result<bool> Evaluate(NotificationContext context, ILogger logger)
    {
        if (context.DurationTicks is null)
        {
            return Failure.From(NotificationConditionResultCodes.ByName("ConditionSettingMissing"),
                logger, ResultDetails.Create("Rule", Name, "Setting", "duration threshold"));
        }

        var threshold = TimeSpan.FromTicks(context.DurationTicks.Value);
        var result = context.Duration > threshold;
        return Result<bool>.Succeeded(context.IsNegated ? !result : result);
    }
}
