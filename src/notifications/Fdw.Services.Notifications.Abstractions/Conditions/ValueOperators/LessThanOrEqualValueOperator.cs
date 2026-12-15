using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The actual value comes before the comparison value or equals it.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationValueOperators), "LessThanOrEqual", RestrictToCurrentCompilation = true)]
public sealed class LessThanOrEqualValueOperator : OrderingValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LessThanOrEqualValueOperator"/> class.
    /// </summary>
    public LessThanOrEqualValueOperator()
        : base("LessThanOrEqual")
    {
    }

    /// <inheritdoc />
    protected override bool Holds(int order) => order <= 0;
}
