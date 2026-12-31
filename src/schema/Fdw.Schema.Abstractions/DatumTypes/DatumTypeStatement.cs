using System;
using System.Collections.Generic;
using System.Linq;

namespace Fdw.Schema;

/// <summary>The datum types a read returns.</summary>
public static class DatumTypeStatement
{
    /// <summary>Says whether a read returns a column of a datum type.</summary>
    /// <param name="type">The column's datum type.</param>
    /// <param name="returned">The datum types the read returns, and no others; empty when not stated.</param>
    /// <param name="leftOut">The datum types the read leaves out of the default set; empty when not stated.</param>
    /// <returns>True when the read returns the column.</returns>
    public static bool Returns(IDatumType type, IReadOnlyList<IDatumType> returned, IReadOnlyList<IDatumType> leftOut)
        => returned is { Count: > 0 }
            ? Holds(returned, type)
            : type.IsDefaultResult && !(leftOut is { Count: > 0 } && Holds(leftOut, type));

    private static bool Holds(IReadOnlyList<IDatumType> types, IDatumType type)
        => types.Any(stated => string.Equals(stated.Name, type.Name, StringComparison.Ordinal));
}
