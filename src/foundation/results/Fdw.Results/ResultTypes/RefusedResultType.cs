using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 12 (120000 to 129999), Refused: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Refused", RestrictToCurrentCompilation = true)]
[ResultBandOption(12)]
[ExcludeFromCodeCoverage]
public sealed class RefusedResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="RefusedResultType"/> class.</summary>
    public RefusedResultType()
        : base(12, "Refused")
    {
    }
}
