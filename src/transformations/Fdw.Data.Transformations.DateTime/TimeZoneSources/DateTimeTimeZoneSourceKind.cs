using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Data.Transformations;

/// <summary>A date and time: one of unspecified kind has no offset and is read in the source time zone.</summary>
[TypeOption(typeof(TimeZoneSourceKinds), "DateTime")]
[ExcludeFromCodeCoverage]
public sealed class DateTimeTimeZoneSourceKind : TimeZoneSourceKindBase
{
    /// <summary>Initializes a new instance of the <see cref="DateTimeTimeZoneSourceKind"/> class.</summary>
    public DateTimeTimeZoneSourceKind()
        : base("DateTime")
    {
    }

    /// <inheritdoc />
    public override bool Holds(object value) => value is DateTime;

    /// <inheritdoc />
    public override DateTimeOffset? Moment(object value, TimeZoneInfo? sourceZone) =>
        (DateTime)value is { Kind: DateTimeKind.Unspecified } written
            ? SourceTimeZone.Moment(written, sourceZone)
            : new DateTimeOffset((DateTime)value);
}
