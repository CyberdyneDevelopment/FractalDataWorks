using System;

namespace Fdw.Data.Abstractions;

/// <summary>Reads a value as a moment, only when it carries a time zone offset (FDW-10370).</summary>
public static class DateMoment
{
    /// <summary>Reads a value as a moment.</summary>
    /// <param name="value">The value.</param>
    /// <returns>
    /// The moment of a <see cref="DateTimeOffset"/>, of a <see cref="DateTime"/> of kind Utc or Local, or of a text with an offset. Null for any other value: no time
    /// zone is filled in, neither UTC nor the host's.
    /// </returns>
    public static DateTimeOffset? Of(object value) => value switch
    {
        DateTimeOffset moment => moment,
        DateTime { Kind: not DateTimeKind.Unspecified } time => new DateTimeOffset(time),
        string text => DateText.WithOffset(text),
        _ => null,
    };
}
