using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 13 (130000 to 139999), PayloadTooLarge: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "PayloadTooLarge", RestrictToCurrentCompilation = true)]
[ResultBandOption(13)]
[ExcludeFromCodeCoverage]
public sealed class PayloadTooLargeResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="PayloadTooLargeResultType"/> class.</summary>
    public PayloadTooLargeResultType()
        : base(13, "PayloadTooLarge")
    {
    }
}
