using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Descriptions;

/// <summary>The values of the <c>DescriptionSearchReach</c> setting (FDW-8143).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(DescriptionSearchReachBase), typeof(IDescriptionSearchReach), typeof(DescriptionSearchReaches))]
public abstract partial class DescriptionSearchReaches : TypeCollectionBase<DescriptionSearchReachBase, IDescriptionSearchReach>
{
}
