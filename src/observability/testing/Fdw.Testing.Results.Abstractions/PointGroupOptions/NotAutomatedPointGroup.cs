using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.PointGroupOptions;

/// <summary>Scenarios whose newest run reached a step nobody has written yet, or one marked pending: written as criteria, not automated.</summary>
[TypeOption(typeof(PointGroups), "NotAutomated")]
[ExcludeFromCodeCoverage]
public sealed class NotAutomatedPointGroup : PointGroupBase
{
    /// <summary>Initializes a new instance of the <see cref="NotAutomatedPointGroup"/> class.</summary>
    public NotAutomatedPointGroup()
        : base("NotAutomated", 3, "Scenarios whose newest run reached a step nobody has written yet, or one marked pending: written as criteria, not automated.")
    {
    }
}
