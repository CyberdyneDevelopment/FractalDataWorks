using System;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using Fdw.Abstractions;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Data.MsSql;

/// <summary>
/// Converts SQL numeric to CLR Decimal.
/// </summary>
[TypeOption(typeof(MsSqlConverters), "Numeric", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class MsSqlNumericConverter()
    : DataTypeConverterBase(
        name: "Numeric",
        sourceType: "numeric",
        targetClrType: typeof(decimal),
        dbType: DbType.Decimal)
{
    /// <inheritdoc/>
    public override object? ToClr(object? dbValue)
    {
        if (dbValue is null or DBNull)
        {
            return null;
        }

        return DecimalValues.From(dbValue);
    }

    /// <inheritdoc/>
    public override object? ToDb(object? clrValue)
    {
        return clrValue;
    }
}
