using System;
using System.Globalization;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Reads text as a date, and keeps whether the text carries a time zone offset (FDW-10361). A text with an offset is a moment; one without is a date
/// and time as written, and no time zone is filled in for it, neither UTC nor the host's.
/// </summary>
public static class DateText
{
    /// <summary>Reads text that carries a time zone offset, or the Z of UTC.</summary>
    /// <param name="text">The text, in the invariant culture.</param>
    /// <returns>The moment; null when the text is no date or carries no offset.</returns>
    public static DateTimeOffset? WithOffset(string text) =>
        Reads(text, out var written) && written.Kind != DateTimeKind.Unspecified
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment)
            ? moment
            : (DateTimeOffset?)null;

    /// <summary>Reads text that carries no time zone offset.</summary>
    /// <param name="text">The text, in the invariant culture.</param>
    /// <returns>The date and time as written, of kind <see cref="DateTimeKind.Unspecified"/>; null when the text is no date or carries an offset.</returns>
    public static DateTime? WithoutOffset(string text) =>
        Reads(text, out var written) && written.Kind == DateTimeKind.Unspecified ? written : (DateTime?)null;

    // RoundtripKind leaves a text without an offset Unspecified; one with an offset is read as Local, and one with a Z as Utc.
    private static bool Reads(string text, out DateTime written) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out written);
}
