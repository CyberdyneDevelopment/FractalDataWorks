using System;
using Fdw.Collections;

namespace Fdw.Data.Transformations;

/// <summary>One type of value a time zone can be applied to.</summary>
public interface ITimeZoneSourceKind : ITypeOption<int, TimeZoneSourceKindBase>
{
    /// <summary>Tells whether a value is of this type, and, for text, a date and time.</summary>
    /// <param name="value">The value, which is not null.</param>
    /// <returns>True when this type holds the value.</returns>
    bool Holds(object value);

    /// <summary>Reads a value of this type as a moment.</summary>
    /// <param name="value">A value this type <see cref="Holds"/>.</param>
    /// <param name="sourceZone">The time zone of a value that has no offset, or null when none is given.</param>
    /// <returns>The moment; null when the value has no offset and <paramref name="sourceZone"/> does not give one for it. No zone is assumed.</returns>
    DateTimeOffset? Moment(object value, TimeZoneInfo? sourceZone);
}
