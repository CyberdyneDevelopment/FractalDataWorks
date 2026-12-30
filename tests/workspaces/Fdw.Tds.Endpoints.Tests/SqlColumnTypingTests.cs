using Fdw.Tds.Endpoints.Hosting;
using Fdw.Tds.Endpoints.Sql.Queries;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Tds.Endpoints.Tests;

/// <summary>FDW-10710: a declared type with no SQL Server equivalent is no refusal; its column has no type until its values are read.</summary>
public sealed class SqlColumnTypingTests
{
    [Fact]
    public void AColumnOfAKnownTypeHasItsSqlType()
        => SqlColumnTyping.Declared(Column(typeof(int), "int"), NullLogger<TdsListener>.Instance).ShouldNotBeNull();

    [Fact]
    public void AColumnOfATypeWithNoSqlEquivalentHasNone()
        => SqlColumnTyping.Declared(Column(null, "geometry"), NullLogger<TdsListener>.Instance).ShouldBeNull();

    private static SqlTableColumn Column(System.Type? clrType, string declaredTypeName)
        => new("Shape", 1, clrType, declaredTypeName, isNullable: true, maxLength: null, isKey: false, isQueryable: true, isFilterable: true);
}
