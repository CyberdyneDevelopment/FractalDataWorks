using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Fires if failure occurs within a time window.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationConditionTypes), "TimeWindow", RestrictToCurrentCompilation = true)]
public sealed class TimeWindowCondition : NotificationConditionTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeWindowCondition"/> class.
    /// </summary>
    public TimeWindowCondition()
        : base("TimeWindow", "schedule", "Info")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21000)]
    public override Result<bool> Evaluate(NotificationContext context, ILogger logger)
    {
        if (context.DurationTicks is null)
        {
            return Failure.From(NotificationConditionResultCodes.ByName("ConditionSettingMissing"),
                logger, ResultDetails.Create("Rule", Name, "Setting", "time window"));
        }

        var windowDuration = TimeSpan.FromTicks(context.DurationTicks.Value);
        var result = context.Duration <= windowDuration;
        return Result<bool>.Succeeded(context.IsNegated ? !result : result);
    }
}
