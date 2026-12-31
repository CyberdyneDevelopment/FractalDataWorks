using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 4 (40000 to 49999), Conflict: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Conflict", RestrictToCurrentCompilation = true)]
[ResultBandOption(4)]
[ExcludeFromCodeCoverage]
public sealed class ConflictResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="ConflictResultType"/> class.</summary>
    public ConflictResultType()
        : base(4, "Conflict")
    {
    }
}
