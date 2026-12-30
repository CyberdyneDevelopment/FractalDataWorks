using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The actual value comes after the comparison value or equals it.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationValueOperators), "GreaterThanOrEqual", RestrictToCurrentCompilation = true)]
public sealed class GreaterThanOrEqualValueOperator : OrderingValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GreaterThanOrEqualValueOperator"/> class.
    /// </summary>
    public GreaterThanOrEqualValueOperator()
        : base("GreaterThanOrEqual")
    {
    }

    /// <inheritdoc />
    protected override bool Holds(int order) => order >= 0;
}
