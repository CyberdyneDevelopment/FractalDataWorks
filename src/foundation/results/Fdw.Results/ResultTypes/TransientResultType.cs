using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 8 (80000 to 89999), Transient: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Transient", RestrictToCurrentCompilation = true)]
[ResultBandOption(8)]
[ExcludeFromCodeCoverage]
public sealed class TransientResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="TransientResultType"/> class.</summary>
    public TransientResultType()
        : base(8, "Transient")
    {
    }
}
