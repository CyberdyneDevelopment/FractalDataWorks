using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Data.Transformations;

/// <summary>Text that reads as a date and time: one without an offset is read in the source time zone.</summary>
[TypeOption(typeof(TimeZoneSourceKinds), "Text")]
[ExcludeFromCodeCoverage]
public sealed class TextTimeZoneSourceKind : TimeZoneSourceKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TextTimeZoneSourceKind"/> class.</summary>
    public TextTimeZoneSourceKind()
        : base("Text")
    {
    }

    /// <inheritdoc />
    public override bool Holds(object value) => value is string text && (DateText.WithOffset(text) is not null || DateText.WithoutOffset(text) is not null);

    /// <inheritdoc />
    public override DateTimeOffset? Moment(object value, TimeZoneInfo? sourceZone) =>
        DateText.WithoutOffset((string)value) is { } written ? SourceTimeZone.Moment(written, sourceZone) : DateText.WithOffset((string)value);
}
