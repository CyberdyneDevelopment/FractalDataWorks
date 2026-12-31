using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Sqlite;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Sqlite;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Search;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests.Search;

/// <summary>
/// FDW-8149: the ranked field search tests a field's description in its own query, as the description queries and the SQLite translator write it, run by
/// a real store. The field descriptions answer a condition and read nothing, a field is found by any part of its description and once however many
/// parts match, a phrase across two parts and a retired description find nothing, and the reach setting does not limit it.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class FieldDescriptionSearchSqliteTests : IAsyncLifetime
{
    private const string Language = "en-US";
    private const string Amount = "00000000-0000-0000-0000-0000000000a1";
    private const string Placed = "00000000-0000-0000-0000-0000000000b1";
    private const string Region = "00000000-0000-0000-0000-0000000000c1";
    private const string Total = "00000000-0000-0000-0000-0000000000d1";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(TestContext.Current.CancellationToken);
        await Execute("CREATE TABLE DataSetField (RowId INTEGER, Id TEXT, Name TEXT);" +
            "CREATE TABLE Description (ThingId TEXT, OwnerId TEXT, DescriptionType TEXT, DescriptionSubType TEXT, Language TEXT, Ordinal INTEGER, Text TEXT, " +
            "IsCurrent INTEGER, IsDeleted INTEGER);");
        var row = 0;
        foreach (var (id, name) in new[] { (Amount, "Amount"), (Placed, "Placed"), (Region, "Region"), (Total, "PremiumTotal") })
            await Execute($"INSERT INTO DataSetField VALUES ({++row}, '{id}', '{name}')");

        // Amount is described in one part; Placed in two, the word in the second; Region's description is retired; PremiumTotal is found by its name and
        // its description both.
        await Describe(Amount, 1, "The premium amount", current: true);
        await Describe(Placed, 1, "When the order was ", current: true);
        await Describe(Placed, 2, "placed at premium rates", current: true);
        await Describe(Region, 1, "The premium region", current: false);
        await Describe(Total, 1, "The premium total", current: true);
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Everything")]
    [InlineData("Names")]
    public async Task AFieldIsFoundOnceByAnyPartOfItsDescriptionWhateverTheReach(string reach)
    {
        var described = await Descriptions(reach).DescribedBy("premium", TestContext.Current.CancellationToken);
        described.HasSucceeded(out var describedValue).ShouldBeTrue(described.CurrentMessage);

        var names = await Names(Either("premium", describedValue!));

        names.ShouldBe(["Amount", "Placed", "PremiumTotal"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APhraseAcrossTwoPartsOfADescriptionFindsNothing()
    {
        var described = await Descriptions("Everything").DescribedBy("was placed", TestContext.Current.CancellationToken);

        (await Names(described.ShouldHaveSucceeded()!)).ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheDescriptionsAnswerAConditionAndReadNothing()
    {
        // The reader and the gateways are strict mocks with nothing set up: a search that still read the descriptions apart, as RowsDescribedBy did, throws.
        var described = await Descriptions("Everything").DescribedBy("premium", TestContext.Current.CancellationToken);

        described.HasSucceeded(out var describedValue).ShouldBeTrue(described.CurrentMessage);
        describedValue.ShouldBeAssignableTo<IRelatedRowsFilter>();
    }

    [Fact]
    public async Task AHostThatStatesNoDescriptionLanguageFailsTheSearch()
    {
        var writer = new Mock<IDescriptionWriter>(MockBehavior.Strict);
        writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(new GenericMessage("language not stated")));

        var described = await new DataSetFieldDescriptions(new Mock<IDescriptionReader>(MockBehavior.Strict).Object, Queries(writer.Object, "Everything"))
            .DescribedBy("premium", TestContext.Current.CancellationToken);

        described.IsFailure.ShouldBeTrue();
    }

    private static FilterGroup Either(string text, IFilterNode described) => new()
    {
        Operator = LogicalOperator.Or,
        Nodes = [new FilterCondition { PropertyName = "Name", Operator = FilterOperators.ByName("Contains"), Value = text }, described],
    };

    private async Task<List<string>> Names(IFilterNode condition)
    {
        var query = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression { Root = condition },
            Ordering = new OrderingExpression { OrderedFields = [new OrderedField { PropertyName = "Name", Direction = SortDirections.ByName("Ascending") }] },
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

    private static DataSetFieldDescriptions Descriptions(string reach)
    {
        var writer = new Mock<IDescriptionWriter>(MockBehavior.Strict);
        writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(Result<string>.Succeeded(Language));
        return new DataSetFieldDescriptions(new Mock<IDescriptionReader>(MockBehavior.Strict).Object, Queries(writer.Object, reach));
    }

    private static DescriptionQueries Queries(IDescriptionWriter writer, string reach)
    {
        var settings = new Mock<IInheritedSettings>(MockBehavior.Strict);
        settings
            .Setup(s => s.InForce(It.IsAny<SettingScope>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<EffectiveSetting>>.Succeeded([new EffectiveSetting(SettingDefinitions.DescriptionSearchReach, "String", null, reach, SettingScope.PlatformLevel, null)]));
        var scopes = new ServiceCollection().AddScoped(_ => settings.Object).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new DescriptionQueries(
            writer, new Mock<IDescriptionReader>(MockBehavior.Strict).Object, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            scopes, new Mock<IAuthenticationContextAccessor>().Object,
            DescriptionServiceTypes.ByName("Default"), "Description");
    }

    // The fields table with the description table beside it in one store, as the related rows condition resolves it.
    private static IDataContainer Containers()
    {
        var path = new Mock<IDataNodePath>();
        var store = new Mock<IDataStore>();
        var fields = Container("DataSetField", path.Object, "RowId", "Id", "Name");
        var descriptions = Container("Description", path.Object, "ThingId", "Text");
        path.Setup(p => p.Store).Returns(store.Object);
        path.Setup(p => p.Containers).Returns([fields, descriptions]);
        store.Setup(s => s.Paths).Returns([path.Object]);
        return fields;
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

    private Task Describe(string thingId, int ordinal, string text, bool current)
        => Execute($"INSERT INTO Description VALUES ('{thingId}', 'dataset', 'DataSetField', 'Text', '{Language}', {ordinal}, '{text}', {(current ? 1 : 0)}, 0)");

    private async Task Execute(string statement)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
