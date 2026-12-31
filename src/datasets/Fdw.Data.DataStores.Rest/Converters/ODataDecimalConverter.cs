using System;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using Fdw.Abstractions;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Data.DataStores.Rest;

/// <summary>
/// Converts OData EDM Decimal to CLR decimal.
/// </summary>
[TypeOption(typeof(ODataConverters), "Decimal", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ODataDecimalConverter()
    : DataTypeConverterBase(
        name: "Decimal",
        sourceType: "Decimal",
        targetClrType: typeof(decimal),
        dbType: DbType.Decimal)
{
    /// <inheritdoc/>
    public override object? ToClr(object? dbValue) =>
        dbValue is DBNull or null ? null : DecimalValues.ChangeType(dbValue, typeof(decimal));

    /// <inheritdoc/>
    public override object? ToDb(object? clrValue) => clrValue;
}
