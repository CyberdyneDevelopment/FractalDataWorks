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
    public override IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)
    {
        if (context.DurationTicks is null)
        {
            return GenericResult<bool>.Failure(
                NotificationConditionResultCodes.ByName("ConditionSettingMissing"),
                logger,
                ResultDetails.Create("Rule", Name, "Setting", "time window"));
        }

        var windowDuration = TimeSpan.FromTicks(context.DurationTicks.Value);
        var result = context.Duration <= windowDuration;
        return GenericResult<bool>.Success(context.IsNegated ? !result : result);
    }
}
