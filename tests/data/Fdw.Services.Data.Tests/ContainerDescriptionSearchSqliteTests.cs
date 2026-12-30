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
/// FDW-8144: a search for containers over their own descriptions and those of their fields and keys, which are described as owned by the data store and so
/// are reached through the container's rows, as the description queries and the SQLite translator write it, run by a real store. A container is returned
/// once, a retired row finds nothing, and the reach setting says which descriptions are looked in.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class ContainerDescriptionSearchSqliteTests : IAsyncLifetime
{
    private const string Language = "en-US";
    private static readonly string Alpha = "00000000-0000-0000-0000-0000000000a1";
    private static readonly string Beta = "00000000-0000-0000-0000-0000000000b1";
    private static readonly string Gamma = "00000000-0000-0000-0000-0000000000c1";
    private static readonly string Delta = "00000000-0000-0000-0000-0000000000d1";
    private static readonly DescribedRows[] Contained =
    [
        new("DataContainerField", "RowId", "DataContainerRowId", "DataContainerField"),
        new("DataContainerKey", "RowId", "DataContainerRowId", "DataContainerKey"),
    ];

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(TestContext.Current.CancellationToken);
        await Execute("CREATE TABLE DataContainer (RowId INTEGER, Id TEXT, Name TEXT);" +
            "CREATE TABLE DataContainerField (Id TEXT, DataContainerRowId INTEGER, IsCurrent INTEGER, IsDeleted INTEGER);" +
            "CREATE TABLE DataContainerKey (Id TEXT, DataContainerRowId INTEGER, IsCurrent INTEGER, IsDeleted INTEGER);" +
            "CREATE TABLE Description (ThingId TEXT, OwnerId TEXT, DescriptionType TEXT, DescriptionSubType TEXT, Language TEXT, Ordinal INTEGER, Text TEXT, " +
            "IsCurrent INTEGER, IsDeleted INTEGER);");
        var row = 0;
        foreach (var (id, name) in new[] { (Alpha, "alpha"), (Beta, "beta"), (Gamma, "gamma"), (Delta, "delta") })
            await Execute($"INSERT INTO DataContainer VALUES ({++row}, '{id}', '{name}')");

        // alpha is described itself; beta through two fields and a key; gamma through a key; delta through a field that is no longer current.
        await Describe(Alpha, "DataContainer", "The premium ledger");
        await Child("DataContainerField", "f-beta-1", 2, current: true);
        await Child("DataContainerField", "f-beta-2", 2, current: true);
        await Child("DataContainerKey", "k-beta", 2, current: true);
        await Child("DataContainerKey", "k-gamma", 3, current: true);
        await Child("DataContainerField", "f-delta", 4, current: false);
        await Describe("f-beta-1", "DataContainerField", "The premium amount");
        await Describe("f-beta-2", "DataContainerField", "The premium date");
        await Describe("k-beta", "DataContainerKey", "One row per premium");
        await Describe("k-gamma", "DataContainerKey", "One row per premium");
        await Describe("f-delta", "DataContainerField", "The old premium");
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Everything", "alpha,beta,gamma")]
    [InlineData("Own", "alpha")]
    [InlineData("Names", "")]
    public async Task AContainerIsFoundOnceByTheDescriptionsTheReachSaysAreLookedIn(string reach, string found)
    {
        var matched = await Queries(reach).MatchingWithRows(
            "Id", "DataContainer", Contained, new DomainSearch("premium", FilterOperators.ByName("Contains")), TestContext.Current.CancellationToken);
        matched.HasSucceeded(out var matchedValue).ShouldBeTrue(matched.CurrentMessage);

        var names = matchedValue!.Count == 0 ? [] : await Names(new FilterGroup { Operator = LogicalOperator.Or, Nodes = [.. matchedValue!] }, 0, 10);

        string.Join(",", names).ShouldBe(found);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APageCountsContainersAndNotTheDescriptionsThatMatch()
    {
        var matched = await Queries("Everything").MatchingWithRows(
            "Id", "DataContainer", Contained, new DomainSearch("premium", FilterOperators.ByName("Contains")), TestContext.Current.CancellationToken);

        var names = await Names(new FilterGroup { Operator = LogicalOperator.Or, Nodes = [.. matched.ShouldHaveSucceeded()!] }, 1, 1);

        names.ShouldBe(["beta"]);
    }

    private async Task<List<string>> Names(IFilterNode condition, int skip, int take)
    {
        var query = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression { Root = condition },
            Ordering = new OrderingExpression { OrderedFields = [new OrderedField { PropertyName = "Name", Direction = SortDirections.ByName("Ascending") }] },
            Paging = new PagingExpression { Skip = skip, Take = take },
        };
        var translated = await new SqliteQueryTranslator().Translate(query, Containers(), NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);
        translated.HasSucceeded(out var translatedValue).ShouldBeTrue(translated.CurrentMessage);

        await using var command = translatedValue.ShouldNotBeNull();
        command.Connection = _connection;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var names = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            names.Add(reader.GetString(reader.GetOrdinal("Name")));

        return names;
    }

    private static DescriptionQueries Queries(string reach)
    {
        var writer = new Mock<IDescriptionWriter>(MockBehavior.Strict);
        writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(Result<string>.Succeeded(Language));
        var settings = new Mock<IInheritedSettings>(MockBehavior.Strict);
        settings
            .Setup(s => s.InForce(It.IsAny<SettingScope>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<EffectiveSetting>>.Succeeded([new EffectiveSetting(SettingDefinitions.DescriptionSearchReach, "String", null, reach, SettingScope.PlatformLevel, null)]));
        var scopes = new ServiceCollection().AddScoped(_ => settings.Object).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new DescriptionQueries(
            writer.Object, new Mock<IDescriptionReader>(MockBehavior.Strict).Object, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            scopes, new Mock<IAuthenticationContextAccessor>().Object,
            DescriptionServiceTypes.ByName("Default"), "Description");
    }

    // The containers table with the field, key and description tables beside it in one store, as the related rows conditions resolve them.
    private static IDataContainer Containers()
    {
        var path = new Mock<IDataNodePath>();
        var store = new Mock<IDataStore>();
        var containers = Container("DataContainer", path.Object, "RowId", "Id", "Name");
        var fields = Container("DataContainerField", path.Object, "Id", "DataContainerRowId");
        var keys = Container("DataContainerKey", path.Object, "Id", "DataContainerRowId");
        var descriptions = Container("Description", path.Object, "ThingId", "Text");
        path.Setup(p => p.Store).Returns(store.Object);
        path.Setup(p => p.Containers).Returns([containers, fields, keys, descriptions]);
        store.Setup(s => s.Paths).Returns([path.Object]);
        return containers;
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

    private Task Describe(string thingId, string type, string text)
        => Execute($"INSERT INTO Description VALUES ('{thingId}', 'store', '{type}', 'Text', '{Language}', 1, '{text}', 1, 0)");

    private Task Child(string table, string id, int containerRow, bool current)
        => Execute($"INSERT INTO {table} VALUES ('{id}', {containerRow}, {(current ? 1 : 0)}, 0)");

    private async Task Execute(string statement)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
