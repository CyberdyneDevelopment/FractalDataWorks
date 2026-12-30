using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Data.RowSources.FixedWidth.Abstractions;

/// <summary>Padding on the right.</summary>
[TypeOption(typeof(FixedWidthPaddings), "Right")]
[ExcludeFromCodeCoverage]
public sealed class RightFixedWidthPadding : FixedWidthPaddingBase
{
    /// <summary>Initializes a new instance of the <see cref="RightFixedWidthPadding"/> class.</summary>
    public RightFixedWidthPadding() : base("Right", false)
    {
    }
}
