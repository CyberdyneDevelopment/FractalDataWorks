using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 6 (60000 to 69999), Configuration: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Configuration", RestrictToCurrentCompilation = true)]
[ResultBandOption(6)]
[ExcludeFromCodeCoverage]
public sealed class ConfigurationResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="ConfigurationResultType"/> class.</summary>
    public ConfigurationResultType()
        : base(6, "Configuration")
    {
    }
}
