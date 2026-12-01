using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// A rule was asked to put a number and a text in order.
/// </summary>
[TypeOption(typeof(NotificationConditionResultCodes), "ConditionValueTypesDiffer", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ConditionValueTypesDifferCode : NotificationConditionResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConditionValueTypesDifferCode"/> class.
    /// </summary>
    public ConditionValueTypesDifferCode()
        : base(21003, "ConditionValueTypesDiffer",
            ResultSeverities.ByName("Error"),
            "The {Rule} rule cannot apply {Operator}: the {Number} is a number and the {Text} is text",
            isRetryable: false)
    {
    }
}
