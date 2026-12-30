using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// A rule was asked to evaluate without a value the run reports that it needs (the watched value, the run's execution status).
/// </summary>
[TypeOption(typeof(NotificationConditionResultCodes), "ConditionObservedValueMissing", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ConditionObservedValueMissingCode : NotificationConditionResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConditionObservedValueMissingCode"/> class.
    /// </summary>
    public ConditionObservedValueMissingCode()
        : base(21001, "ConditionObservedValueMissing",
            ResultSeverities.ByName("Error"),
            "The {Rule} rule was given no {Value} to evaluate",
            isRetryable: false)
    {
    }
}
