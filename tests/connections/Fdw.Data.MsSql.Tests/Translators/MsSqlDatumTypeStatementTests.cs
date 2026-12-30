using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql;
using Fdw.Schema;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>The columns a SQL Server query selects for each datum type statement.</summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlDatumTypeStatementTests
{
    [Fact]
    public async Task ANamedListReturnsExactlyThoseDatumTypes()
    {
        var sql = await Sql(new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = [DatumTypes.Metadata] });

        sql.ShouldContain("CreatedBy");
        sql.ShouldNotContain("Title");
        sql.ShouldNotContain("TenantId");
    }

    [Fact]
    public async Task ALeftOutDatumTypeNarrowsTheDefault()
    {
        var sql = await Sql(new QueryCommand<Dictionary<string, object?>> { LeftOutDatumTypes = [DatumTypes.Identifier] });

        sql.ShouldContain("Title");
        sql.ShouldNotContain("Code");
        sql.ShouldNotContain("CreatedBy");
        sql.ShouldNotContain("TenantId");
    }

    [Fact]
    public async Task NothingStatedReturnsTheDefault()
    {
        var sql = await Sql(new QueryCommand<Dictionary<string, object?>>());

        sql.ShouldContain("Title");
        sql.ShouldContain("Code");
        sql.ShouldNotContain("CreatedBy");
        sql.ShouldNotContain("TenantId");
    }

    private static async Task<string> Sql(QueryCommand<Dictionary<string, object?>> query)
    {
        var result = await new MsSqlQueryTranslator().Translate(query, Container(), NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var command).ShouldBeTrue(result.CurrentMessage);
        return command!.CommandText;
    }

    private static IStorageContainer Container()
    {
        var schema = new ContainerSchema
        {
            Fields = [Field("Code", DatumTypes.Identifier), Field("Title", DatumTypes.Attribute), Field("CreatedBy", DatumTypes.Metadata), Field("TenantId", DatumTypes.Privileged)],
        };
        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns("Orders");
        container.As<IStorageContainer>().Setup(c => c.Name).Returns("Orders");
        container.As<IStorageContainer>().Setup(c => c.Path).Returns(new DatabasePath("", "dbo", "Orders"));
        container.Setup(c => c.Schema).Returns(schema);
        container.Setup(c => c.Metadata).Returns(new Dictionary<string, object>());
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());
        return container.Object;
    }

    private static IField Field(string name, IDatumType type)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.Role).Returns(type);
        return field.Object;
    }
}
