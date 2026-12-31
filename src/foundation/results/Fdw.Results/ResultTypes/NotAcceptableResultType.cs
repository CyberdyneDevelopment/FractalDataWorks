using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 14 (140000 to 149999), NotAcceptable: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "NotAcceptable", RestrictToCurrentCompilation = true)]
[ResultBandOption(14)]
[ExcludeFromCodeCoverage]
public sealed class NotAcceptableResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="NotAcceptableResultType"/> class.</summary>
    public NotAcceptableResultType()
        : base(14, "NotAcceptable")
    {
    }
}
