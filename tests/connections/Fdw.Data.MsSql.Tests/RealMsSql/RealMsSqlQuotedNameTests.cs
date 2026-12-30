using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using static Fdw.Data.MsSql.Tests.RealMsSql.RealMsSqlSupport;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>A container read or written at another name on a real SQL Server (FDW-10845): the whole name is one table name, brackets included.</summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class RealMsSqlQuotedNameTests(RealMsSqlFixture fixture) : IClassFixture<RealMsSqlFixture>
{
    // SQL Server's number for a table that does not exist.
    private const int InvalidObjectName = 208;

    private static readonly TestContainers.Column[] Columns = [new("Id")];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ATableWithABracketInItsNameIsWrittenAndRead()
    {
        fixture.RequireDatabase();
        var declared = await CreateTable(fixture.Unique("Plain"));
        var name = await CreateTable(fixture.Unique("odd]name [x"));
        var moved = At(declared, name);

        (await Run(fixture, Insert(), moved)).ShouldBe(1);

        (await Count(name)).ShouldBe(2);
        (await Count(declared)).ShouldBe(1);
        (await RowsRead(moved)).ShouldBe(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ANameThatClosesTheBracketIsATableThatDoesNotExist(bool write)
    {
        fixture.RequireDatabase();
        var declared = await CreateTable(fixture.Unique("Plain"));
        var kept = await CreateTable(fixture.Unique("Kept"));
        var ending = write ? "(Id) VALUES (5)" : string.Empty;
        var moved = At(declared, $"{declared}] {ending}; DELETE FROM [{fixture.Schema}].[{kept}]; --");

        var refused = await Should.ThrowAsync<SqlException>(() => Run(fixture, write ? Insert() : Read(), moved));

        refused.Number.ShouldBe(InvalidObjectName);
        (await Count(kept)).ShouldBe(1);
        (await Count(declared)).ShouldBe(1);
    }

    private static InsertCommand<Dictionary<string, object?>> Insert() => new([Row(("Id", 9))]);

    private static QueryCommand<Dictionary<string, object?>> Read() => new();

    private IDataContainer At(string declared, string name) =>
        ReaddressedContainer.TryMake(Container(fixture, declared, Columns).Object, null, name).ShouldNotBeNull();

    // One row to start with.
    private async Task<string> CreateTable(string name)
    {
        await fixture.Exec($"CREATE TABLE {Quoted(name)} (Id int NOT NULL); INSERT INTO {Quoted(name)} (Id) VALUES (1);");
        return name;
    }

    private async Task<int> Count(string name) => (await fixture.Scalar($"SELECT COUNT(*) FROM {Quoted(name)}")).ShouldBeOfType<int>();

    // Quoted here by hand, so the test does not rest on the dialect it proves.
    private string Quoted(string name) => $"[{fixture.Schema}].[{name.Replace("]", "]]", StringComparison.Ordinal)}]";

    private async Task<int> RowsRead(IDataContainer container)
    {
        var translated = await Translate(Read(), container, TestContext.Current.CancellationToken);
        translated.IsSuccess.ShouldBeTrue($"translation failed: {translated.Code?.Name}");
        await using var connection = await fixture.Open();
        var read = translated.ShouldHaveSucceeded().ShouldNotBeNull();
        read.Connection = connection;
        await using var rows = await read.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var count = 0;
        while (await rows.ReadAsync(TestContext.Current.CancellationToken))
            count++;
        return count;
    }
}
