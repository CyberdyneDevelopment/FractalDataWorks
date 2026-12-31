using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 3 (30000 to 39999), Missing: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Missing", RestrictToCurrentCompilation = true)]
[ResultBandOption(3)]
[ExcludeFromCodeCoverage]
public sealed class MissingResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="MissingResultType"/> class.</summary>
    public MissingResultType()
        : base(3, "Missing")
    {
    }
}
