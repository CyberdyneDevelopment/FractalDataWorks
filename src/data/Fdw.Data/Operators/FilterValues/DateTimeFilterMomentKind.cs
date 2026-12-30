using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Data;

/// <summary>A date and time. One of kind Utc or Local carries an offset; one of no kind carries none and stays as written (FDW-10361).</summary>
[TypeOption(typeof(FilterMomentKinds), "DateTime")]
[ExcludeFromCodeCoverage]
public sealed class DateTimeFilterMomentKind : FilterMomentKindBase
{
    /// <summary>Initializes a new instance of the <see cref="DateTimeFilterMomentKind"/> class.</summary>
    public DateTimeFilterMomentKind()
        : base("DateTime")
    {
    }

    /// <inheritdoc />
    public override bool Holds(object value) => value is DateTime;

    /// <inheritdoc />
    public override FilterMoment ToMoment(object value) =>
        (DateTime)value is { Kind: DateTimeKind.Unspecified } written
            ? new FilterMoment(written, CarriesOffset: false)
            : new FilterMoment(((DateTime)value).ToUniversalTime(), CarriesOffset: true);
}
