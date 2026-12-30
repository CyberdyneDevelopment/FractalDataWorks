using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.PointGroupOptions;

/// <summary>Scenarios whose newest run passed: every step and hook of it passed.</summary>
[TypeOption(typeof(PointGroups), "Passing")]
[ExcludeFromCodeCoverage]
public sealed class PassingPointGroup : PointGroupBase
{
    /// <summary>Initializes a new instance of the <see cref="PassingPointGroup"/> class.</summary>
    public PassingPointGroup()
        : base("Passing", 1, "Scenarios whose newest run passed: every step and hook of it passed.")
    {
    }
}
