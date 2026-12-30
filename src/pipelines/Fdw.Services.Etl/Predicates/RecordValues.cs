using System;
using System.Collections.Generic;
using System.Globalization;
using Fdw.Data;

namespace Fdw.Services.Etl.Predicates;

/// <summary>
/// How a record's value is compared with the text a condition names. The rules are the ones the Filter stage has always
/// applied: a point in time compares as a point in time, a number as a number, anything else as text ignoring case. Two dates without a time zone
/// offset compare as written; one of each is refused before it is ordered, because no time zone is assumed (FDW-10370).
/// </summary>
internal static class RecordValues
{
    public static bool TextEquals(IDictionary<string, object?> record, string fieldName, string expected)
    {
        if (!record.TryGetValue(fieldName, out var actual))
        {
            return false;
        }

        if (actual is null)
        {
            return string.IsNullOrEmpty(expected);
        }

        return string.Equals(actual.ToString(), expected, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether the record's value and the text are dates of which one has a time zone offset and the other has none.</summary>
    public static bool MixesOffsets(IDictionary<string, object?> record, string fieldName, string text) =>
        record.TryGetValue(fieldName, out var actual) && actual is not null
        && TryGetMoment(actual, out var actualMoment)
        && FilterMomentKinds.Read(text) is { } textMoment
        && actualMoment.CarriesOffset != textMoment.CarriesOffset;

    /// <summary>
    /// The sign of the record's value against the text, or <see langword="null"/> when the record holds no value there.
    /// </summary>
    /// <exception cref="InvalidOperationException">One date has an offset and the other has none; ask <see cref="MixesOffsets"/> first.</exception>
    public static int? Order(IDictionary<string, object?> record, string fieldName, string text)
    {
        if (!record.TryGetValue(fieldName, out var actual) || actual is null)
        {
            return null;
        }

        if (TryGetMoment(actual, out var actualMoment)
            && FilterMomentKinds.Read(text) is { } textMoment)
        {
            return actualMoment.CarriesOffset == textMoment.CarriesOffset
                ? actualMoment.Time.CompareTo(textMoment.Time)
                : throw new InvalidOperationException($"The dates of field '{fieldName}' cannot be ordered: one has a time zone offset and the other has none.");
        }

        if (TryGetDecimal(actual, out var actualNumber)
            && decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var textNumber))
        {
            return actualNumber.CompareTo(textNumber);
        }

        return string.Compare(actual.ToString(), text, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsTrue(IDictionary<string, object?> record, string fieldName)
    {
        if (!record.TryGetValue(fieldName, out var value))
        {
            return false;
        }

        return value is not null && RecordValueShapes.Of(value).IsTrue(value);
    }

    private static bool TryGetMoment(object value, out FilterMoment moment) => RecordValueShapes.Of(value).TryMoment(value, out moment);

    private static bool TryGetDecimal(object value, out decimal number) => RecordValueShapes.Of(value).TryDecimal(value, out number);
}
