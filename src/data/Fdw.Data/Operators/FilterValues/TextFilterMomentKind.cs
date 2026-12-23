using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Data;

/// <summary>Text that reads as a date and time, with the offset it carries or none.</summary>
[TypeOption(typeof(FilterMomentKinds), "Text")]
[ExcludeFromCodeCoverage]
public sealed class TextFilterMomentKind : FilterMomentKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TextFilterMomentKind"/> class.</summary>
    public TextFilterMomentKind()
        : base("Text")
    {
    }

    /// <inheritdoc />
    public override bool Holds(object value) => value is string text && (DateText.WithOffset(text) is not null || DateText.WithoutOffset(text) is not null);

    /// <inheritdoc />
    public override FilterMoment ToMoment(object value) =>
        DateText.WithOffset((string)value) is { } moment ? new FilterMoment(moment.UtcDateTime, CarriesOffset: true)
            : DateText.WithoutOffset((string)value) is { } written ? new FilterMoment(written, CarriesOffset: false)
            : throw new InvalidOperationException("The text is not a date and time; only a value this kind holds is read.");
}
