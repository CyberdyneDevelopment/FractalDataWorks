using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The actual value comes after the comparison value.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationValueOperators), "GreaterThan", RestrictToCurrentCompilation = true)]
public sealed class GreaterThanValueOperator : OrderingValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GreaterThanValueOperator"/> class.
    /// </summary>
    public GreaterThanValueOperator()
        : base("GreaterThan")
    {
    }

    /// <inheritdoc />
    protected override bool Holds(int order) => order > 0;
}
