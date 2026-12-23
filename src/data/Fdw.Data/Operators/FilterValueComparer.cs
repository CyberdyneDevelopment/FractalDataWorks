using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Fdw.Data;

/// <summary>
/// Compares a row value against a filter value in memory.
/// </summary>
/// <remarks>
/// Used when the translator cannot express the filter natively and the connector has to prune the
/// rows itself. Kept in one place so a CSV and a SQL table agree on what a filter means; the
/// operators own the operation, this owns the comparison.
/// </remarks>
public static class FilterValueComparer
{
    /// <summary>Whether two values are equal.</summary>
    /// <remarks>
    /// Numerics compare by value across types — a row holding int 5 satisfies a filter written as
    /// "5", because the filter came off a wire or a form and carries no type. Strings compare
    /// case-insensitively, matching what SQL Server does under its default collation, so the same
    /// filter does not mean two things depending on the source.
    /// Dates compare as dates when at least one side is a date value (FDW-10361): two that carry an offset as moments, two that
    /// carry none as written. Two texts compare as text even when both look like a date, as a text column does in SQL Server: the
    /// codes "1-2" and "1/2" are not equal.
    /// </remarks>
    /// <exception cref="InvalidOperationException">One date carries an offset and the other none; ask <see cref="EqualityMixesOffsets"/> first.</exception>
    public static bool AreEqual(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (FilterNumberKinds.Read(left) is { } l && FilterNumberKinds.Read(right) is { } r)
        {
            return l == r;
        }

        if ((left is not string || right is not string) && FilterMomentKinds.Read(left) is { } ld && FilterMomentKinds.Read(right) is { } rd)
        {
            return Comparable(ld, rd) && ld.Time == rd.Time;
        }

        return string.Equals(AsText(left), AsText(right), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Orders two values, returning the usual negative, zero or positive.</summary>
    /// <remarks>
    /// A null on either side yields 0, so an ordering comparison against a missing value never
    /// matches rather than throwing. Anything not numeric and not a date falls back to an ordinal
    /// string comparison. Two dates that carry an offset compare as moments, two that carry none as written.
    /// </remarks>
    /// <exception cref="InvalidOperationException">One date carries an offset and the other none; ask <see cref="MixesOffsets"/> first.</exception>
    public static int Compare(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return 0;
        }

        if (FilterNumberKinds.Read(left) is { } l && FilterNumberKinds.Read(right) is { } r)
        {
            return l.CompareTo(r);
        }

        if (FilterMomentKinds.Read(left) is { } ld && FilterMomentKinds.Read(right) is { } rd && Comparable(ld, rd))
        {
            return ld.Time.CompareTo(rd.Time);
        }

        return string.Compare(AsText(left), AsText(right), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether <paramref name="left"/> appears in <paramref name="right"/>.</summary>
    /// <remarks>
    /// The right side of an In is a collection when it came from code and a comma-separated string
    /// when it came off a wire. Both are accepted because both arrive.
    /// </remarks>
    public static bool IsIn(object? left, object? right) => Items(right).Any(item => AreEqual(left, item));

    /// <summary>Whether two values are dates of which one carries a time zone offset and the other none, so no order of them is known.</summary>
    /// <param name="left">The value from the row.</param>
    /// <param name="right">The value from the filter.</param>
    /// <returns>True when they cannot be compared without assuming a time zone, which nothing does (FDW-10361).</returns>
    public static bool MixesOffsets(object? left, object? right) =>
        (FilterNumberKinds.Read(left) is null || FilterNumberKinds.Read(right) is null)
        && FilterMomentKinds.Read(left) is { } ld && FilterMomentKinds.Read(right) is { } rd
        && ld.CarriesOffset != rd.CarriesOffset;

    /// <summary>As <see cref="MixesOffsets"/>, for equality: two texts compare as text, so they never mix.</summary>
    /// <param name="left">The value from the row.</param>
    /// <param name="right">The value from the filter.</param>
    /// <returns>True when their equality cannot be judged without assuming a time zone.</returns>
    public static bool EqualityMixesOffsets(object? left, object? right) =>
        (left is not string || right is not string) && MixesOffsets(left, right);

    /// <summary>As <see cref="EqualityMixesOffsets"/>, for a list: whether any of its values mixes with the row's.</summary>
    /// <param name="left">The value from the row.</param>
    /// <param name="right">The list, as <see cref="IsIn"/> takes it.</param>
    /// <returns>True when membership cannot be judged without assuming a time zone.</returns>
    public static bool AnyMixesOffsets(object? left, object? right) => Items(right).Any(item => EqualityMixesOffsets(left, item));

    /// <summary>The value as text, invariant, never null.</summary>
    public static string AsText(object? value) => FilterTextKinds.Of(value);

    private static IEnumerable<object?> Items(object? list) => list switch
    {
        null => [],
        string text => text.Split(',').Select(part => part.Trim()),
        IEnumerable items => items.Cast<object?>(),
        _ => [list],
    };

    // Reached with a mixed pair only by a caller that did not ask MixesOffsets: it must not get an answer that assumes a time zone.
    private static bool Comparable(FilterMoment left, FilterMoment right)
    {
        if (left.CarriesOffset != right.CarriesOffset)
        {
            throw new InvalidOperationException("A date with a time zone offset cannot be compared with one without; the caller refuses such a filter before it judges a row.");
        }

        return true;
    }
}
