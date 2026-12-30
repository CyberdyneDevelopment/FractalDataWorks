using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 9 (90000 to 99999), Internal: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Internal", RestrictToCurrentCompilation = true)]
[ResultBandOption(9)]
[ExcludeFromCodeCoverage]
public sealed class InternalResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="InternalResultType"/> class.</summary>
    public InternalResultType()
        : base(9, "Internal")
    {
    }
}
