using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Data.RowSources.FixedWidth.Abstractions;

/// <summary>The base of the padding sides.</summary>
[ExcludeFromCodeCoverage]
public abstract class FixedWidthPaddingBase : TypeOptionBase<FixedWidthPaddingBase>, IFixedWidthPadding
{
    /// <summary>Initializes a new instance of the <see cref="FixedWidthPaddingBase"/> class.</summary>
    /// <param name="name">The padding's name.</param>
    /// <param name="padsLeft">Whether the padding goes before the value.</param>
    protected FixedWidthPaddingBase(string name, bool padsLeft) : base(name)
    {
        PadsLeft = padsLeft;
    }

    /// <inheritdoc />
    public bool PadsLeft { get; }
}
