using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 15 (150000 to 159999), TooManyRequests: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "TooManyRequests", RestrictToCurrentCompilation = true)]
[ResultBandOption(15)]
[ExcludeFromCodeCoverage]
public sealed class TooManyRequestsResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="TooManyRequestsResultType"/> class.</summary>
    public TooManyRequestsResultType()
        : base(15, "TooManyRequests")
    {
    }
}
