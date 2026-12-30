using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;
using Fdw.Data.RowSources.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// The values one record holds in a join's key columns, in the order of the join's column pairs (FDW-6810), in the form
/// <see cref="KeyValuesComparer"/> compares (FDW-8053). A join of one pair is the case of one value.
/// </summary>
internal static class CompositeJoinKey
{
    /// <summary>Reads a record's key.</summary>
    /// <param name="record">The record to read.</param>
    /// <param name="fields">The record's key columns, one for each column pair.</param>
    /// <param name="key">The key, when every key column holds a value.</param>
    /// <returns>False when any key column holds no value: such a record matches nothing, as SQL's equality matches no NULL.</returns>
    public static bool TryRead(DataRecord record, IReadOnlyList<string> fields, [NotNullWhen(true)] out object?[]? key)
    {
        var values = new object?[fields.Count];
        for (var index = 0; index < fields.Count; index++)
        {
            if (record[fields[index]] is not { } value)
            {
                key = null;
                return false;
            }

            values[index] = value;
        }

        key = KeyValuesComparer.Normalise(values);
        return true;
    }
}
