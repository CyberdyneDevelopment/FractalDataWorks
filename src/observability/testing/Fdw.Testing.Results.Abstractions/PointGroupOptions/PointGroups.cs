using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.PointGroupOptions;

/// <summary>The groups test points are counted in, in order Passing, Failing, NotAutomated, NoEvidence (FDW-9685, from TechCom's TC-1560).</summary>
[TypeCollection(typeof(PointGroupBase), typeof(IPointGroup), typeof(PointGroups))]
[ExcludeFromCodeCoverage]
public abstract partial class PointGroups : TypeCollectionBase<PointGroupBase, IPointGroup>
{
}
