using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Abstract type for date-and-time values without timezone offset.
/// </summary>
/// <remarks>
/// Maps to: SQL Server <c>datetime2</c>/<c>datetime</c>,
/// PostgreSQL <c>timestamp without time zone</c>, C# <see cref="System.DateTime"/>.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DataTypes), "DateTime")]
public sealed class DateTimeDataType : DataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="DateTimeDataType"/> class.</summary>
    public DateTimeDataType()
        : base(name: "DateTime")
    {
    }

    /// <inheritdoc />
    public override Type ClrType => typeof(DateTime);

    /// <inheritdoc />
    /// <remarks>A text with an offset is the UTC time of that moment, of kind Utc. A text without one is the date and time as written, of no kind.</remarks>
    public override object? Parse(string text) => DateText.WithOffset(text) is { } moment ? moment.UtcDateTime : DateText.WithoutOffset(text);

    /// <inheritdoc />
    public override string Format(object value) => ((DateTime)value).ToString("O", System.Globalization.CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override bool IsWrittenBare => false;
}
