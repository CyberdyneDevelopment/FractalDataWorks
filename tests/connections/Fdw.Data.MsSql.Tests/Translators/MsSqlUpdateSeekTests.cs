using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Tests.TestSupport;
using Fdw.Results;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>
/// An update that requires a seek (FDW-10448) forces it and leaves only its key open to it; an update that requires none is the statement it always was.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlUpdateSeekTests
{
    private static readonly Guid Member = new("00000001-0000-0000-0000-000000000001");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AnUpdateThatSeeksItsRowsLeavesOnlyItsKeyOpenToTheSeek()
    {
        using var sql = await Sql(Update(seeksRows: true));

        sql.CommandText.ShouldBe(
            "UPDATE t SET [Implementation] = @set_Implementation, [Name] = @set_Name FROM [data].[DataSet] AS t WITH (FORCESEEK) "
            + "WHERE [Id] = @where_p0 AND CASE WHEN [IsCurrent] = 1 AND [IsDeleted] = 0 THEN 1 ELSE 0 END = 1");
        sql.Parameters["@where_p0"].Value.ShouldBe(Member);
        sql.Parameters["@set_Name"].Value.ShouldBe("Orders");
        sql.Parameters["@set_Implementation"].Value.ShouldBe("Compound");
        sql.Parameters.Count.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AnUpdateThatRequiresNoSeekTakesNoHint()
    {
        using var sql = await Sql(Update(seeksRows: false));

        sql.CommandText.ShouldBe(
            "UPDATE [data].[DataSet] SET [Implementation] = @set_Implementation, [Name] = @set_Name "
            + "WHERE ([Id] = @where_p0 AND [IsCurrent] = 1 AND [IsDeleted] = 0)");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AnUpdateThatSeeksItsRowsReturnsColumnsBeforeItsFromClause()
    {
        using var sql = await Sql(Update(seeksRows: true, "Id"));

        sql.CommandText.ShouldContain(" OUTPUT inserted.[Id] FROM [data].[DataSet] AS t WITH (FORCESEEK) WHERE ");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AnUpdateNarrowedToAScopeStillSeeksItsRows()
    {
        using var sql = await Sql(Update(seeksRows: true).NarrowedTo(new FilterExpression { Root = Equal("Name", "Scoped") }));

        sql.CommandText.ShouldContain(" WITH (FORCESEEK) WHERE ");
    }

    private static UpdateCommand<Dictionary<string, object?>> Update(bool seeksRows, params string[] returned) => new(
        new Dictionary<string, object?>(StringComparer.Ordinal) { ["Implementation"] = "Compound", ["Name"] = "Orders" })
    {
        Filter = new FilterExpression
        {
            Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = [Equal("Id", Member), Equal("IsCurrent", true), Equal("IsDeleted", false)] },
        },
        Sets = ["Implementation", "Name"],
        ReturnColumns = returned,
        SeeksRows = seeksRows,
    };

    private static FilterCondition Equal(string column, object value)
        => new() { PropertyName = column, Operator = FilterOperators.ByName("Equal"), Value = value };

    private static async Task<SqlCommand> Sql(IDataCommand command)
    {
        var container = TestContainers.Create(
            "data", "DataSet", "Table",
            new("RowId", true), new("Id"), new("Implementation"), new("Name"), new("IsCurrent"), new("IsDeleted"));
        container.Setup(c => c.Keys).Returns(TestPrimaryKeys.On("RowId"));
        IGenericResult<SqlCommand> translated = await new MsSqlUpdateTranslator().Translate(
            command, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
        return translated.Value!;
    }
}
