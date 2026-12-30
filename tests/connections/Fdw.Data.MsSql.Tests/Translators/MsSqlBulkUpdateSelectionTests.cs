using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Updates;
using Fdw.Data.MsSql.Tests.TestSupport;
using Fdw.Data.MsSql.Translators;
using Fdw.Results;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>
/// FDW-8719: a bulk update chooses its write columns by selection and says whether a null in a source row is written. One statement stays one statement:
/// skipping nulls is the staged value kept only when it is not null, row by row inside the UPDATE.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlBulkUpdateSelectionTests
{
    private readonly MsSqlBulkUpdateTranslator _sut = new();

    private static readonly List<Dictionary<string, object?>> Rows =
    [
        new() { ["Code"] = "A", ["Name"] = "Name A", ["Status"] = null },
        new() { ["Code"] = "B", ["Name"] = null, ["Status"] = "open" },
    ];

    private async Task<Result<SqlCommand>> Run(BulkUpdateOptions options, params TestContainers.Column[] columns)
    {
        var container = TestContainers.Table("Customers", columns.Length == 0 ? TestContainers.Columns("Code", "Name", "Status") : columns);
        container.Setup(c => c.Keys).Returns(TestPrimaryKeys.On("Code"));
        return await _sut.Translate(new BulkUpdateCommand<Dictionary<string, object?>>(Rows, options), container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AllWritesEveryUpdatableColumnTheRowsCarryAndNeverTheKey()
    {
        var result = await Run(new BulkUpdateOptions(["Code"], UpdateFieldSelection.OfAll(UpdateNullHandlings.ByName("Write"))));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var sql = resultValue!.CommandText;
        sql.ShouldContain("t.[Name] = s.[Name]");
        sql.ShouldContain("t.[Status] = s.[Status]");
        sql.ShouldNotContain("SET t.[Code]");
        sql.ShouldNotContain("COALESCE");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AllNeverWritesASystemProvidedColumnTheRowsCarry()
    {
        // FDW-9139: the rule of which fields an update may set is one shared rule, and a system-provided field is the store's to fill.
        var result = await Run(
            new BulkUpdateOptions(["Code"], UpdateFieldSelection.OfAll(UpdateNullHandlings.ByName("Write"))),
            new TestContainers.Column("Code"), new TestContainers.Column("Name"), new TestContainers.Column("Status", IsSystemProvided: true));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var sql = resultValue!.CommandText;
        sql.ShouldContain("t.[Name] = s.[Name]");
        sql.ShouldNotContain("t.[Status]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADatumTypeListWritesAllAndOnlyTheColumnsOfThatType()
    {
        var result = await Run(
            new BulkUpdateOptions(["Code"], UpdateFieldSelection.OfDatumTypes(UpdateNullHandlings.ByName("Write"), "Descriptive")),
            new TestContainers.Column("Code"), new TestContainers.Column("Name", DatumType: "Descriptive"), new TestContainers.Column("Status"));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var sql = resultValue!.CommandText;
        sql.ShouldContain("t.[Name] = s.[Name]");
        sql.ShouldNotContain("t.[Status]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task SkippingNullsKeepsTheRowsOwnValueWhereASourceRowHoldsANull()
    {
        var result = await Run(new BulkUpdateOptions(["Code"], UpdateFieldSelection.OfColumns(UpdateNullHandlings.ByName("Skip"), "Name")));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.CommandText.ShouldContain("t.[Name] = COALESCE(s.[Name], t.[Name])");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AColumnTheTargetDoesNotDeclareIsRefusedWhenASelectionListsIt()
    {
        var result = await Run(new BulkUpdateOptions(["Code"], UpdateFieldSelection.OfColumns(UpdateNullHandlings.ByName("Write"), "Missing")));

        result.IsSuccess.ShouldBeFalse();
    }
}
