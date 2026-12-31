using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Data.RowSources.FixedWidth.Abstractions;

/// <summary>The padding sides.</summary>
[TypeCollection(typeof(FixedWidthPaddingBase), typeof(IFixedWidthPadding), typeof(FixedWidthPaddings))]
[ExcludeFromCodeCoverage]
public abstract partial class FixedWidthPaddings : TypeCollectionBase<FixedWidthPaddingBase, IFixedWidthPadding>
{
}
