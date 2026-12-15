using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Policies;

/// <summary>Pauses the schedule until a person enables it again; a run it already started finishes.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PauseKinds), "UntilEnabled")]
public sealed class UntilEnabledPauseKind : PauseKindBase
{
    /// <summary>Initializes a new instance of the <see cref="UntilEnabledPauseKind"/> class.</summary>
    public UntilEnabledPauseKind()
        : base("UntilEnabled", "Pauses the schedule until a person enables it again; a run it already started finishes.", keepsHold: false, takesMinutes: false)
    {
    }
}
