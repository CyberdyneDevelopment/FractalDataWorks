using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// The actual value comes before the comparison value.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(NotificationValueOperators), "LessThan", RestrictToCurrentCompilation = true)]
public sealed class LessThanValueOperator : OrderingValueOperatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LessThanValueOperator"/> class.
    /// </summary>
    public LessThanValueOperator()
        : base("LessThan")
    {
    }

    /// <inheritdoc />
    protected override bool Holds(int order) => order < 0;
}
