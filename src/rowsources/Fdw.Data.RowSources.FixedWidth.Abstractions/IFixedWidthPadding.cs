using Fdw.Collections;

namespace Fdw.Data.RowSources.FixedWidth.Abstractions;

/// <summary>The side a value is padded on in a fixed-width field.</summary>
public interface IFixedWidthPadding : ITypeOption<int, FixedWidthPaddingBase>
{
    /// <summary>Gets a value indicating whether the padding goes before the value.</summary>
    bool PadsLeft { get; }
}
