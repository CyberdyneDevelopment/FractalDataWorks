using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// A rule was asked to evaluate without a setting of its own that it needs (its operator, comparison value, threshold, limit, window or expected status).
/// </summary>
[TypeOption(typeof(NotificationConditionResultCodes), "ConditionSettingMissing", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ConditionSettingMissingCode : NotificationConditionResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConditionSettingMissingCode"/> class.
    /// </summary>
    public ConditionSettingMissingCode()
        : base(21000, "ConditionSettingMissing",
            ResultSeverities.ByName("Error"),
            "The {Rule} rule has no {Setting} to evaluate with",
            isRetryable: false)
    {
    }
}
