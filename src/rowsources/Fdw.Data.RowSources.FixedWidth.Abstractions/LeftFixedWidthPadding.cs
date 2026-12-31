using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Data.RowSources.FixedWidth.Abstractions;

/// <summary>Padding on the left.</summary>
[TypeOption(typeof(FixedWidthPaddings), "Left")]
[ExcludeFromCodeCoverage]
public sealed class LeftFixedWidthPadding : FixedWidthPaddingBase
{
    /// <summary>Initializes a new instance of the <see cref="LeftFixedWidthPadding"/> class.</summary>
    public LeftFixedWidthPadding() : base("Left", true)
    {
    }
}
