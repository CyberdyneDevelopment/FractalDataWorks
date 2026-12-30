using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// A rule was asked to evaluate with an operator it does not know.
/// </summary>
[TypeOption(typeof(NotificationConditionResultCodes), "ConditionOperatorUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ConditionOperatorUnknownCode : NotificationConditionResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConditionOperatorUnknownCode"/> class.
    /// </summary>
    public ConditionOperatorUnknownCode()
        : base(21002, "ConditionOperatorUnknown",
            ResultSeverities.ByName("Error"),
            "The {Rule} rule does not know the operator {Operator}",
            isRetryable: false)
    {
    }
}
