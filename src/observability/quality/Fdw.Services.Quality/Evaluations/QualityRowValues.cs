using System.Collections.Generic;
using System.Globalization;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>How the Quality types read a field of a row (FDW-9497).</summary>
public static class QualityRowValues
{
    /// <summary>Whether a row's field is missing, null or blank text.</summary>
    /// <param name="row">The row.</param>
    /// <param name="field">The field.</param>
    /// <returns><see langword="true"/> when the field holds no value.</returns>
    public static bool IsBlank(IReadOnlyDictionary<string, object?> row, string field) =>
        !row.TryGetValue(field, out var value) || value is null || (value is string text && string.IsNullOrWhiteSpace(text));

    /// <summary>A row's field as text.</summary>
    /// <param name="row">The row.</param>
    /// <param name="field">The field.</param>
    /// <returns>The text; none when the field is missing or null.</returns>
    public static string? TextOf(IReadOnlyDictionary<string, object?> row, string field) =>
        row.TryGetValue(field, out var value) ? value?.ToString() : null;

    /// <summary>A row's field as a number.</summary>
    /// <param name="row">The row.</param>
    /// <param name="field">The field.</param>
    /// <returns>The number; none when the field is missing, null or not a number.</returns>
    public static double? NumberOf(IReadOnlyDictionary<string, object?> row, string field) =>
        double.TryParse(TextOf(row, field), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>Reads a limit stated as text as a number.</summary>
    /// <param name="text">The limit.</param>
    /// <param name="number">The number; none when no limit is stated.</param>
    /// <returns><see langword="false"/> when a limit is stated and is not a number.</returns>
    public static bool TryLimit(string? text, out double? number)
    {
        number = null;
        if (text is null)
        {
            return true;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var read))
        {
            return false;
        }

        number = read;
        return true;
    }
}
