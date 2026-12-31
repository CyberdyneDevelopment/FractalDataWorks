using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Sqlite;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Sqlite;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-8143: a list search over descriptions stored in parts, as the description queries and the SQLite translator write it, run by a real store. Contains
/// matches any part, starts with the first part, exact the first when no second follows; a thing is returned once and keeps its row with no description; the
/// own text comes back put together in part order, and parts that are not 1 to n fail.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class DescriptionSearchSqliteTests : IAsyncLifetime
{
    private const string Language = "en-US";
    private static readonly string Alpha = "00000000-0000-0000-0000-0000000000a1";
    private static readonly string Beta = "00000000-0000-0000-0000-0000000000b1";
    private static readonly string Gamma = "00000000-0000-0000-0000-0000000000c1";
    private static readonly string Delta = "00000000-0000-0000-0000-0000000000d1";
    private static readonly string Epsilon = "00000000-0000-0000-0000-0000000000e1";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(TestContext.Current.CancellationToken);
        await Execute("CREATE TABLE DataSet (Id TEXT, Name TEXT);" +
            "CREATE TABLE Description (ThingId TEXT, OwnerId TEXT, DescriptionType TEXT, DescriptionSubType TEXT, Language TEXT, Ordinal INTEGER, Text TEXT, " +
            "IsCurrent INTEGER, IsDeleted INTEGER);");
        foreach (var (id, name) in new[] { (Alpha, "alpha"), (Beta, "beta"), (Gamma, "gamma"), (Delta, "delta"), (Epsilon, "epsilon") })
            await Execute($"INSERT INTO DataSet VALUES ('{id}', '{name}')");

        await Part(Alpha, null, "DataSet", 1, "The premium ledger");

        // Written out of order, so only the order of the parts puts the text together.
        await Part(Beta, null, "DataSet", 3, " totals");
        await Part(Beta, null, "DataSet", 1, "Orders by region");
        await Part(Beta, null, "DataSet", 2, " quarterly premium");
        await Part("00000000-0000-0000-0000-0000000000f1", Gamma, "DataSetField", 1, "Counts the claims");
        await Part(Delta, null, "DataSet", 1, "premium", language: "fr-FR");
        await Part(Epsilon, null, "DataSet", 1, "premium", current: false);
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("premium", "Contains", "alpha,beta")]
    [InlineData("claims", "Contains", "gamma")]
    [InlineData("gam", "Contains", "gamma")]
    [InlineData("region quarterly", "Contains", "")]
    [InlineData("The premium", "StartsWith", "alpha")]
    [InlineData(" quarterly", "StartsWith", "")]
    [InlineData("Orders by", "StartsWith", "beta")]
    [InlineData("The premium ledger", "Equal", "alpha")]
    [InlineData("Orders by region", "Equal", "")]
    [InlineData("Counts the claims", "Equal", "gamma")]
    public async Task ASearchFindsEachThingOnceByItsNamesAndTheDescriptionsOfIt(string text, string match, string found)
    {
        var rows = await Search(new DomainSearch(text, FilterOperators.ByName(match)), skip: 0, take: 10);

        string.Join(",", rows.Select(row => (string)row["Name"]!)).ShouldBe(found);
    }

    // FDW-8148: a filter on a thing's own description reaches no description of what it contains (gamma's field), no other language (delta) and no row that is not
    // current (epsilon), and holds the part rules, in the one query that reads the page.
    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("premium", "Contains", "alpha,beta")]
    [InlineData("claims", "Contains", "")]
    [InlineData("Orders by", "StartsWith", "beta")]
    [InlineData(" quarterly", "StartsWith", "")]
    [InlineData("The premium ledger", "Equal", "alpha")]
    [InlineData("Orders by region", "Equal", "")]
    public async Task AFilterOnTheOwnDescriptionFindsOnlyThingsWhoseOwnTextOfTodayMatches(string text, string match, string found)
    {
        var queries = Queries();
        var described = await queries.Describing("Id", "DataSet", new DomainSearch(text, FilterOperators.ByName(match)), TestContext.Current.CancellationToken);
        described.HasSucceeded(out var describedValue).ShouldBeTrue(described.CurrentMessage);

        var rows = await Read(new FilterExpression { Root = describedValue! }, (await queries.OwnText("DataSet", "Id", TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull(), 0, 10);

        string.Join(",", rows.Select(row => (string)row["Name"]!)).ShouldBe(found);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APageCountsThingsAndNotTheirParts()
    {
        var rows = await Search(new DomainSearch("premium", FilterOperators.ByName("Contains")), skip: 1, take: 1);

        rows.Select(row => (string)row["Name"]!).ShouldBe(["beta"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task EachRowCarriesItsOwnDescriptionPutTogetherAndOneWithNoneKeepsItsRow()
    {
        var queries = Queries();
        var join = (await queries.OwnText("DataSet", "Id", TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();
        var rows = await Read(null, join, 0, 10);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            var taken = await queries.Take(row, join, "DataSet", Guid.Parse((string)row["Id"]!), text => texts[(string)row["Name"]!] = text, TestContext.Current.CancellationToken);
            taken.IsSuccess.ShouldBeTrue(taken.CurrentMessage);
        }

        rows.Count.ShouldBe(5);
        texts.ShouldBe(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["alpha"] = "The premium ledger",
            ["beta"] = "Orders by region quarterly premium totals",
        });
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("DELETE FROM Description WHERE ThingId = '00000000-0000-0000-0000-0000000000b1' AND Ordinal = 2")]
    [InlineData("INSERT INTO Description SELECT * FROM Description WHERE ThingId = '00000000-0000-0000-0000-0000000000b1' AND Ordinal = 2")]
    [InlineData("DELETE FROM Description WHERE ThingId = '00000000-0000-0000-0000-0000000000b1' AND Ordinal = 1")]
    public async Task APartMissingOrRepeatedFailsTheRowInPlaceOfAShortenedText(string breaking)
    {
        await Execute(breaking);
        var queries = Queries();
        var join = (await queries.OwnText("DataSet", "Id", TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull();
        var row = (await Read(null, join, 0, 10)).Single(row => (string)row["Name"]! == "beta");

        var taken = await queries.Take(row, join, "DataSet", Guid.Parse(Beta), _ => throw new InvalidOperationException("No text is taken from broken parts."), TestContext.Current.CancellationToken);

        taken.IsFailure.ShouldBeTrue();
        taken.Messages[^1].Code.ShouldBe("Descriptions-91400");
    }

    private async Task<List<Dictionary<string, object?>>> Search(DomainSearch search, int skip, int take)
    {
        var queries = Queries();
        var described = await queries.Matching("Id", "DataSet", ["DataSetField"], search, TestContext.Current.CancellationToken);
        described.HasSucceeded(out var describedValue).ShouldBeTrue(described.CurrentMessage);
        List<IFilterNode> any = [new FilterCondition { PropertyName = "Name", Operator = search.Match, Value = search.Text }, .. describedValue!];

        return await Read(
            new FilterExpression { Root = new FilterGroup { Operator = LogicalOperator.Or, Nodes = any } },
            (await queries.OwnText("DataSet", "Id", TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldNotBeNull(),
            skip,
            take);
    }

    private async Task<List<Dictionary<string, object?>>> Read(IFilterExpression? filter, IJoinExpression join, int skip, int take)
    {
        var query = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = filter,
            Joins = [join],
            Ordering = new OrderingExpression { OrderedFields = [new OrderedField { PropertyName = "Name", Direction = SortDirections.ByName("Ascending") }] },
            Paging = new PagingExpression { Skip = skip, Take = take },
        };
        var translated = await new SqliteQueryTranslator().Translate(query, DataSetContainer(), NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);
        translated.HasSucceeded(out var translatedValue).ShouldBeTrue(translated.CurrentMessage);

        await using var command = translatedValue.ShouldNotBeNull();
        command.CommandText.ShouldContain("group_concat(");
        command.Connection = _connection;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }

        return rows;
    }

    private static DescriptionQueries Queries()
    {
        var writer = new Mock<IDescriptionWriter>(MockBehavior.Strict);
        writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(Result<string>.Succeeded(Language));
        var settings = new Mock<IInheritedSettings>(MockBehavior.Strict);
        settings
            .Setup(s => s.InForce(It.IsAny<SettingScope>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<EffectiveSetting>>.Succeeded([]));
        var scopes = new ServiceCollection().AddScoped(_ => settings.Object).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new DescriptionQueries(
            writer.Object, new Mock<IDescriptionReader>(MockBehavior.Strict).Object, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            scopes, new Mock<IAuthenticationContextAccessor>().Object,
            DescriptionServiceTypes.ByName("Default"), "Description");
    }

    // The data set table with the description table beside it in one store, as the related rows condition and the gathered join resolve it.
    private static IDataContainer DataSetContainer()
    {
        var path = new Mock<IDataNodePath>();
        var store = new Mock<IDataStore>();
        var dataSets = Container("DataSet", path.Object, "Id", "Name");
        var descriptions = Container("Description", path.Object, "ThingId", "Text");
        path.Setup(p => p.Store).Returns(store.Object);
        path.Setup(p => p.Containers).Returns([dataSets, descriptions]);
        store.Setup(s => s.Paths).Returns([path.Object]);
        return dataSets;
    }

    private static IDataContainer Container(string name, IDataNodePath parent, params string[] columns)
    {
        var fields = columns.Select(column =>
        {
            var field = new Mock<IField>();
            field.Setup(f => f.Name).Returns(column);
            return field.Object;
        }).ToArray();
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields);

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Parent).Returns(parent);
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.Metadata).Returns(new Dictionary<string, object>(StringComparer.Ordinal));
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());
        var storage = container.As<IStorageContainer>();
        storage.Setup(c => c.Name).Returns(name);
        storage.Setup(c => c.Path).Returns(new SqliteDatabasePath(name));
        return container.Object;
    }

    private Task Part(string thingId, string? ownerId, string type, int ordinal, string text, string language = Language, bool current = true)
        => Execute(
            $"INSERT INTO Description VALUES ('{thingId}', {(ownerId is null ? "NULL" : $"'{ownerId}'")}, '{type}', 'Text', '{language}', {ordinal}, '{text}', " +
            $"{(current ? 1 : 0)}, 0)");

    private async Task Execute(string statement)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
