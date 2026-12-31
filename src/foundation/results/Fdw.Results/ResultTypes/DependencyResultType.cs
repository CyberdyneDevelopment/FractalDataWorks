using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Results;

/// <summary>
/// Band 7 (70000 to 79999), Dependency: passes the failure up as the caller's type.
/// </summary>
[TypeOption(typeof(ResultTypes), "Dependency", RestrictToCurrentCompilation = true)]
[ResultBandOption(7)]
[ExcludeFromCodeCoverage]
public sealed class DependencyResultType : BandResultTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="DependencyResultType"/> class.</summary>
    public DependencyResultType()
        : base(7, "Dependency")
    {
    }
}
