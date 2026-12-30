using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.PointGroupOptions;

/// <summary>Scenarios whose newest run failed or was ambiguous: the code or the step bindings are wrong.</summary>
[TypeOption(typeof(PointGroups), "Failing")]
[ExcludeFromCodeCoverage]
public sealed class FailingPointGroup : PointGroupBase
{
    /// <summary>Initializes a new instance of the <see cref="FailingPointGroup"/> class.</summary>
    public FailingPointGroup()
        : base("Failing", 2, "Scenarios whose newest run failed or was ambiguous: the code or the step bindings are wrong.")
    {
    }
}
