using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Updates;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Schema;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using Shouldly;
using Xunit;

namespace Fdw.Data.PostgreSql.Tests.Translators;

/// <summary>
/// FDW-9139: a PostgreSQL update never writes a field the container marks system-provided (a DEFAULT-filled column declared in configuration). 1.8.0 left
/// that exclusion out of PostgreSQL's copy of the rule of which fields an update may set; MsSql and Sqlite had it. The rule is now one shared one.
/// </summary>
[Collection(nameof(PostgreSqlTestCollection))]
public sealed class PostgreSqlBulkUpdateSystemProvidedTests
{
    private readonly PostgreSqlBulkUpdateTranslator _sut = new();

    private static IStorageContainer Container()
    {
        var fields = new (string Name, bool SystemProvided)[] { ("code", false), ("name", false), ("created_at", true) }.Select(column =>
        {
            var field = new Mock<IField>();
            field.Setup(f => f.Name).Returns(column.Name);
            field.Setup(f => f.IsSystemProvided).Returns(column.SystemProvided);
            field.Setup(f => f.Role).Returns(DatumTypes.NotYetTyped);
            return field.Object;
        }).ToArray();
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns("customers");
        container.Setup(c => c.Path).Returns(new PostgreSqlDatabasePath(null, "public", "customers"));
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.Keys).Returns(TestPrimaryKeys.On("code"));
        container.Setup(c => c.Metadata).Returns(new Dictionary<string, object>());
        return container.Object;
    }

    private static readonly List<Dictionary<string, object?>> Rows =
    [
        new() { ["code"] = "A", ["name"] = "Name A", ["created_at"] = "2026-12-05" },
    ];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAllSelectionNeverSetsASystemProvidedColumnTheRowsCarry()
    {
        var result = await _sut.Translate(
            new BulkUpdateCommand<Dictionary<string, object?>>(Rows, new BulkUpdateOptions(["code"], UpdateFieldSelection.OfAll(UpdateNullHandlings.ByName("Write")))),
            Container(),
            NullLogger.Instance,
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var translated).ShouldBeTrue(result.CurrentMessage);
        var sql = translated.ShouldNotBeNull().CommandText;
        sql.ShouldContain("\"name\" = s.\"name\"");
        sql.ShouldNotContain("\"created_at\" =");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task SkippingNullsKeepsTheRowsOwnValueWhereASourceRowHoldsANull()
    {
        // FDW-8719: Skip is the staged value kept only when it is not null, row by row inside the one UPDATE.
        var result = await _sut.Translate(
            new BulkUpdateCommand<Dictionary<string, object?>>(Rows, new BulkUpdateOptions(["code"], UpdateFieldSelection.OfColumns(UpdateNullHandlings.ByName("Skip"), "name"))),
            Container(),
            NullLogger.Instance,
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var translated).ShouldBeTrue(result.CurrentMessage);
        translated.ShouldNotBeNull().CommandText.ShouldContain("\"name\" = COALESCE(s.\"name\", t.\"name\")");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ADatumTypeSelectionNeverSetsASystemProvidedColumnOfThatType()
    {
        var result = await _sut.Translate(
            new BulkUpdateCommand<Dictionary<string, object?>>(
                Rows, new BulkUpdateOptions(["code"], UpdateFieldSelection.OfDatumTypes(UpdateNullHandlings.ByName("Write"), DatumTypes.NotYetTyped.Name))),
            Container(),
            NullLogger.Instance,
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var translated).ShouldBeTrue(result.CurrentMessage);
        var sql = translated.ShouldNotBeNull().CommandText;
        sql.ShouldContain("\"name\" = s.\"name\"");
        sql.ShouldNotContain("\"created_at\" =");
    }
}
