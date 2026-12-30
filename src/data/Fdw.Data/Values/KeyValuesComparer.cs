using System;
using System.Collections.Generic;

namespace Fdw.Data;

/// <summary>
/// Equality of the key values of two records matched in memory, element by element: numbers by value whatever their type
/// (<see cref="NumberValues"/>), text by case or without it as the comparer was made, everything else by its own equality. A null equals a null and
/// nothing else.
/// </summary>
/// <remarks>
/// The one comparison of keys in memory (FDW-8053): the Federated data set's join and the Graph's merge join and lookup make it with the server's
/// choice (<c>IInMemoryJoinPolicy</c>); the Graph's distinct and latest-by group keys ignoring case. Compare values <see cref="Normalise"/> returned.
/// </remarks>
public sealed class KeyValuesComparer : IEqualityComparer<object?[]>
{
    private readonly StringComparer _text;

    /// <summary>Initializes a new instance of the <see cref="KeyValuesComparer"/> class.</summary>
    /// <param name="ignoreCase">Whether text that differs only in case is equal.</param>
    public KeyValuesComparer(bool ignoreCase) => _text = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>Turns a record's key values into the form this comparer compares.</summary>
    /// <param name="values">The key values, in key order.</param>
    /// <returns>The values, each number in its key form.</returns>
    public static object?[] Normalise(object?[] values)
    {
        var normalised = new object?[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            if (values[index] is { } value)
                normalised[index] = NumberValues.AsKey(value);
        }

        return normalised;
    }

    /// <inheritdoc />
    public bool Equals(object?[]? x, object?[]? y)
    {
        if (x is null || y is null || x.Length != y.Length)
        {
            return false;
        }

        for (var index = 0; index < x.Length; index++)
        {
            if (!ValueEquals(x[index], y[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public int GetHashCode(object?[] obj)
    {
        var hash = new HashCode();
        foreach (var value in obj)
        {
            // Why Add(value): HashCode hashes a null as the framework does, with no stand-in value (FDW-3580).
            if (value is string text)
                hash.Add(_text.GetHashCode(text));
            else
                hash.Add(value);
        }

        return hash.ToHashCode();
    }

    private bool ValueEquals(object? left, object? right) =>
        left is string leftText && right is string rightText ? _text.Equals(leftText, rightText) : object.Equals(left, right);
}
