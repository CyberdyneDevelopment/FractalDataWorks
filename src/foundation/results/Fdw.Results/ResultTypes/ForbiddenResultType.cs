using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 10 (100000 to 109999), Forbidden: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Forbidden", RestrictToCurrentCompilation = true)]
[ResultBandOption(10)]
[ExcludeFromCodeCoverage]
public sealed class ForbiddenResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="ForbiddenResultType"/> class.</summary>
    public ForbiddenResultType()
        : base(10, "Forbidden")
    {
    }
}
