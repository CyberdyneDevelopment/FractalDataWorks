using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 2 (20000 to 29999), Validation: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Validation", RestrictToCurrentCompilation = true)]
[ResultBandOption(2)]
[ExcludeFromCodeCoverage]
public sealed class ValidationResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="ValidationResultType"/> class.</summary>
    public ValidationResultType()
        : base(2, "Validation")
    {
    }
}
