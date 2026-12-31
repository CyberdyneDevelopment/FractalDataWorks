using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 11 (110000 to 119999), GatewayTimeout: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "GatewayTimeout", RestrictToCurrentCompilation = true)]
[ResultBandOption(11)]
[ExcludeFromCodeCoverage]
public sealed class GatewayTimeoutResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="GatewayTimeoutResultType"/> class.</summary>
    public GatewayTimeoutResultType()
        : base(11, "GatewayTimeout")
    {
    }
}
