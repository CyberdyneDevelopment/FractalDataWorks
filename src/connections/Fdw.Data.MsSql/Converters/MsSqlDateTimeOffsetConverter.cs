using System;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Data.MsSql;

/// <summary>
/// Converts SQL datetimeoffset to CLR DateTimeOffset.
/// </summary>
[TypeOption(typeof(MsSqlConverters), "DateTimeOffset", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class MsSqlDateTimeOffsetConverter()
    : DataTypeConverterBase(
        name: "DateTimeOffset",
        sourceType: "datetimeoffset",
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
