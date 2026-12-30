using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Fdw.Testing.DataTests;

/// <summary>
/// Compares the values of a key, field by field. Whole numbers are equal whatever their width, and bytes by content, so an <c>int</c> key and the
/// <c>bigint</c> that refers to it compare alike on every connection. Text compares exactly, by case too.
/// </summary>
internal sealed class DataTestKeyComparer : IEqualityComparer<object?[]>
{
    /// <summary>The comparer.</summary>
    public static readonly DataTestKeyComparer Instance = new();

    private DataTestKeyComparer() { }

    /// <inheritdoc />
    public bool Equals(object?[]? x, object?[]? y)
        => ReferenceEquals(x, y) || (x is not null && y is not null && x.Length == y.Length && x.Zip(y).All(pair => Same(pair.First, pair.Second)));

    /// <inheritdoc />
    public int GetHashCode(object?[] obj)
    {
        var hash = new HashCode();
        foreach (var value in obj)
        {
            if (value is byte[] bytes)
                hash.AddBytes(bytes);
            else
                hash.Add(Comparable(value));
        }

        return hash.ToHashCode();
    }

    /// <summary>The values as a failure shows them.</summary>
    /// <param name="values">The key's values.</param>
    /// <returns>The values with a comma between them; an empty one as <c>(empty)</c>.</returns>
    public static string Text(object?[] values)
        => string.Join(", ", values.Select(value => value switch
        {
            null => "(empty)",
            byte[] bytes => string.Concat("0x", Convert.ToHexString(bytes)),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        }));

    private static bool Same(object? x, object? y)
        => x is byte[] left && y is byte[] right ? left.AsSpan().SequenceEqual(right) : Equals(Comparable(x), Comparable(y));

    private static object? Comparable(object? value)
        => value is byte or sbyte or short or ushort or int or uint or long or ulong
            ? Convert.ToDecimal(value, CultureInfo.InvariantCulture)
            : value;
}
