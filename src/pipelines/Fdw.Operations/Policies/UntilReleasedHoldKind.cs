using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Policies;

/// <summary>Refuses new runs until a person releases the hold (POST /policies/{Id}/release).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(HoldKinds), "UntilReleased")]
public sealed class UntilReleasedHoldKind : HoldKindBase
{
    /// <summary>Initializes a new instance of the <see cref="UntilReleasedHoldKind"/> class.</summary>
    public UntilReleasedHoldKind()
        : base("UntilReleased", "Refuses new runs until a person releases the hold (POST /policies/{Id}/release).", keepsHold: true, takesMinutes: false)
    {
    }
}
