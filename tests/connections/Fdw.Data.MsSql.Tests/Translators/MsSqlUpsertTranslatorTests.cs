using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Upserts;
using Fdw.Commands.Data.ValueSources;
using Fdw.Data.MsSql.Tests.TestSupport;
using Fdw.Data.MsSql.ValueSources;
using Fdw.Data.MsSql.Translators;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlUpsertTranslatorTests
{
    private readonly MsSqlUpsertTranslator _sut = new();

    private static List<Dictionary<string, object?>> Rows() =>
    [
        new() { ["Code"] = "A", ["Name"] = "Alpha" },
        new() { ["Code"] = "B", ["Name"] = "Beta" },
    ];

    private static UpsertOptions Plain() => new(["Code"], ["Name"], ["Code", "Name"]);

    private async Task<Result<Microsoft.Data.SqlClient.SqlCommand>> Run(UpsertOptions options, params string[] columns)
    {
        var container = TestContainers.Table("Customers", TestContainers.Columns(columns));
        return await _sut.Translate(new UpsertCommand<Dictionary<string, object?>>(Rows(), options), container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void NameIsUpsert() => _sut.Name.ShouldBe("Upsert");

    [Fact]
    public async Task StagesRowsAsOneJsonParameterAndUpdatesThenInserts()
    {
        var result = await Run(Plain(), "Code", "Name");

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var sql = resultValue!.CommandText;
        sql.ShouldContain("OPENJSON(@fdw_rows)");
        sql.ShouldContain("UPDATE t SET t.[Name] = s.[Name] FROM [dbo].[Customers] AS t");
        sql.ShouldContain("INSERT INTO [dbo].[Customers] ([Code], [Name]) SELECT s.[Code], s.[Name]");
        sql.ShouldContain("WHERE NOT EXISTS");
        ((string)resultValue.Parameters["@fdw_rows"].Value).ShouldContain("Alpha");
    }

    [Fact]
    public async Task ValuesAreNeverConcatenatedIntoTheStatement()
    {
        var result = await Run(Plain(), "Code", "Name");

        result.ShouldHaveSucceeded()!.CommandText.ShouldNotContain("Alpha");
        result.ShouldHaveSucceeded().CommandText.ShouldNotContain("Beta");
    }

    [Fact]
    public async Task UnchangedRowsAreExcludedByANullSafeCompare()
    {
        var result = await Run(Plain(), "Code", "Name");

        result.ShouldHaveSucceeded()!.CommandText.ShouldContain("t.[Name] <> s.[Name] OR (t.[Name] IS NULL AND s.[Name] IS NOT NULL)");
    }

    [Fact]
    public async Task EmptyCompareColumnsUpdateEveryMatchedRow()
    {
        var result = await Run(new UpsertOptions(["Code"], [], ["Code", "Name"]), "Code", "Name");

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE (1 = 1)");
    }

    [Fact]
    public async Task UnknownColumnIsRefusedWithItsOwnCode()
    {
        var result = await Run(new UpsertOptions(["Code"], ["Missing"], ["Code", "Missing"]), "Code", "Name");

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22062");
    }

    [Fact]
    public async Task UnsafeColumnNameIsRefused()
    {
        var result = await Run(new UpsertOptions(["Code"], ["Name]; DROP TABLE x;--"], ["Code", "Name]; DROP TABLE x;--"]), "Code", "Name");

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22066");
    }

    [Fact]
    public async Task CompareColumnThatIsAlsoAKeyIsRefused()
    {
        var result = await Run(new UpsertOptions(["Code"], ["Code"], ["Code", "Name"]), "Code", "Name");

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22063");
    }

    [Fact]
    public async Task AComputedKeyColumnIsRefusedWithItsOwnCode()
    {
        var container = TestContainers.Table("Customers", new TestContainers.Column("Code", IsComputed: true), new TestContainers.Column("Name"));

        var result = await _sut.Translate(
            new UpsertCommand<Dictionary<string, object?>>(Rows(), Plain()), container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22064");
    }

    [Fact]
    public async Task AnIdentityCompareColumnIsRefusedWithItsOwnCode()
    {
        var container = TestContainers.Table("Customers", new TestContainers.Column("Code"), new TestContainers.Column("Name", IsIdentity: true));

        var result = await _sut.Translate(
            new UpsertCommand<Dictionary<string, object?>>(Rows(), Plain()), container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22065");
    }

    [Fact]
    public async Task ASequenceOrderedByAColumnThatIsNotWrittenIsRefusedWithItsOwnCode()
    {
        var options = new UpsertOptions(["Code"], ["Name"], ["Code", "Name"])
        {
            ValueSources = [new ColumnValueBinding("Seq", new NextSequenceValueSource("OrderSeq", ["Region"], "dbo"))],
        };

        var result = await Run(options, "Code", "Name", "Seq", "Region");

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages.Select(m => m.Code).ShouldContain("CMDDATA-22068");
    }

    [Fact]
    public async Task SourceRowMissingAColumnIsRefusedNotSentAsNull()
    {
        var container = TestContainers.Table("Customers", TestContainers.Columns("Code", "Name"));
        var rows = new List<Dictionary<string, object?>> { new() { ["Code"] = "A" } };

        var result = await _sut.Translate(
            new UpsertCommand<Dictionary<string, object?>>(rows, Plain()), container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        // FDW-6952: the row staging reason answers its own code, not MSSQL-21006 with the reason as a detail.
        result.Messages.Select(m => m.Code).ShouldContain("MSSQL-21040");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Name");
    }

    [Fact]
    public async Task VersioningClosesTheCurrentRowAndOpensANewOne()
    {
        var options = new UpsertOptions(["Code"], ["Name"], ["Code", "Name"])
        {
            Versioning = new VersioningOptions("EffectiveFrom", "EffectiveTo") { CurrentFlagColumn = "IsCurrent" },
        };

        var result = await Run(options, "Code", "Name", "EffectiveFrom", "EffectiveTo", "IsCurrent");

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var sql = resultValue!.CommandText;
        sql.ShouldContain("DECLARE @fdw_now datetimeoffset(7) = SYSDATETIMEOFFSET()");
        sql.ShouldContain("UPDATE t SET t.[EffectiveTo] = @fdw_now, t.[IsCurrent] = 0");
        sql.ShouldContain("t.[EffectiveTo] IS NULL AND (");
        sql.ShouldContain("([Code], [Name], [EffectiveFrom], [EffectiveTo], [IsCurrent]) SELECT s.[Code], s.[Name], @fdw_now, NULL, 1");
        sql.ShouldContain("e.[EffectiveTo] IS NULL");
    }

    [Fact]
    public async Task InsertOnlyMarkerRowsAreNeverClosed()
    {
        var options = new UpsertOptions(["Code"], ["Name"], ["Code", "Name"])
        {
            Versioning = new VersioningOptions("EffectiveFrom", "EffectiveTo") { InsertOnlyRule = new InsertOnlyRule("Source", "manual") },
        };

        var result = await Run(options, "Code", "Name", "EffectiveFrom", "EffectiveTo", "Source");

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("AND (t.[Source] IS NULL OR t.[Source] <> @fdw_marker)");
        resultValue.Parameters["@fdw_marker"].Value.ShouldBe("manual");
    }

    [Fact]
    public async Task ConstantValueSourceFillsAnInsertOnlyColumnFromAParameter()
    {
        var options = new UpsertOptions(["Code"], ["Name"], ["Code", "Name"])
        {
            ValueSources = [new ColumnValueBinding("LoadedBy", new ConstantValueSource("etl"))],
        };

        var result = await Run(options, "Code", "Name", "LoadedBy");

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("[LoadedBy]");
        resultValue.Parameters["@fdw_const1"].Value.ShouldBe("etl");
    }

    [Fact]
    public async Task SequenceValueSourceOrdersByTheListedColumns()
    {
        var options = new UpsertOptions(["Code"], ["Name"], ["Code", "Name"])
        {
            ValueSources = [new ColumnValueBinding("Seq", new NextSequenceValueSource("OrderSeq", ["Name"], "dbo"))],
        };

        var result = await Run(options, "Code", "Name", "Seq");

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("NEXT VALUE FOR [dbo].[OrderSeq] OVER (ORDER BY [s].[Name])");
    }

    [Fact]
    public async Task UuidV7ValueSourceIsRenderedInTheInsertOnlyAndNeverInTheUpdateOrTheCompare()
    {
        var options = new UpsertOptions(["Code"], ["Name"], ["Code", "Name"])
        {
            ValueSources = [new ColumnValueBinding("PublicId", new UuidV7ValueSource())],
        };

        var result = await Run(options, "Code", "Name", "PublicId");

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var sql = resultValue!.CommandText;
        sql.ShouldContain("INSERT INTO [dbo].[Customers] ([Code], [Name], [PublicId]) SELECT s.[Code], s.[Name], CAST(STUFF(");
        sql.ShouldContain("AS uniqueidentifier) FROM #fdw_");
        sql.ShouldContain("DATEDIFF_BIG(MILLISECOND, '19700101', SYSUTCDATETIME())");
        sql.ShouldContain("UPDATE t SET t.[Name] = s.[Name] FROM [dbo].[Customers] AS t");
        sql[..sql.IndexOf("INSERT INTO [dbo].[Customers]", StringComparison.Ordinal)].ShouldNotContain("PublicId");
        sql.ShouldNotContain("t.[PublicId]");
        sql.ShouldNotContain("s.[PublicId]");
    }

    [Fact]
    public void UuidV7RendererRendersOnlyItsOwnKind()
    {
        var context = new MsSqlValueSourceContext(new Microsoft.Data.SqlClient.SqlCommand(), TSqlDialect.Instance, "s");
        var renderer = new MsSqlUuidV7ValueRenderer();

        var rendered = renderer.Render(new UuidV7ValueSource(), context).ShouldNotBeNull();
        rendered.ShouldStartWith("CAST(STUFF(");
        rendered.ShouldEndWith("AS uniqueidentifier)");
        renderer.Render(new CurrentTimestampValueSource(), context).ShouldBeNull();
    }

    [Fact]
    public async Task BulkUpsertTranslatesTheSameWay()
    {
        var container = TestContainers.Table("Customers", TestContainers.Columns("Code", "Name"));

        var result = await new MsSqlBulkUpsertTranslator().Translate(
            new BulkUpsertCommand<Dictionary<string, object?>>(Rows(), Plain()), container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("OPENJSON(@fdw_rows)");
    }
}
