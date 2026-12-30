using System;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Data.PostgreSql;

/// <summary>
/// Converts PostgreSQL timestamp with time zone to CLR DateTimeOffset.
/// </summary>
[TypeOption(typeof(PostgreSqlConverters), "TimestampTz", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PostgreSqlTimestampTzConverter()
    : DataTypeConverterBase(
        name: "TimestampTz",
        sourceType: "timestamptz",
        targetClrType: typeof(DateTimeOffset),
        dbType: DbType.DateTimeOffset)
{
    /// <inheritdoc/>
    public override object? ToClr(object? dbValue)
    {
        if (dbValue is null or DBNull)
        {
            return null;
        }

        // A value without an offset is refused: no time zone is assumed for it.
        return DateMoment.Of(dbValue)
            ?? throw new InvalidCastException($"Cannot convert {dbValue.GetType().Name} to DateTimeOffset: it has no time zone offset");
    }

    /// <inheritdoc/>
    public override object? ToDb(object? clrValue)
    {
        return clrValue;
    }
}
