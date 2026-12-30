using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 5 (50000 to 59999), Auth: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Auth", RestrictToCurrentCompilation = true)]
[ResultBandOption(5)]
[ExcludeFromCodeCoverage]
public sealed class AuthResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="AuthResultType"/> class.</summary>
    public AuthResultType()
        : base(5, "Auth")
    {
    }
}
