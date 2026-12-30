using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Sqlite;
using Fdw.Messages;
using Fdw.Operations;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Connections.Sqlite;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Fdw.Web.Api.Tests.Endpoints.Quality;

/// <summary>
/// The real evaluation provider over a descriptions table kept in SQLite (FDW-9497): the provider writes, reads and removes the texts of an evaluation and of
/// its described children through stand-ins of the description writer and reader that keep the rows in the table, and a list search runs the real description
/// queries, with the description types the provider declares, against the evaluations it saved.
/// </summary>
/// <remarks>
/// Why the writer and reader are stand-ins and the search is real: the writer's own rules (parts, languages, versions) are covered by DescriptionServiceTests; what
/// FDW-9497 restores is that the provider hands the values' texts to them as owned by the evaluation and declares their type to the search. The search is the SQL
/// the description queries write, run by SQLite, so a value's text finds the evaluation only when the owner the provider wrote is the evaluation.
/// </remarks>
internal sealed class QualityValueDescriptionStore : IDisposable
{
    private const string Language = "en-US";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Lazy<EvaluationConfigurationProvider> _provider;

    public QualityValueDescriptionStore()
    {
        _connection.Open();
        Execute(
            "CREATE TABLE Evaluation (Id TEXT, Name TEXT);" +
            "CREATE TABLE Description (ThingId TEXT, ThingName TEXT, OwnerId TEXT, OwnerName TEXT, DescriptionType TEXT, DescriptionSubType TEXT, Language TEXT, " +
            "Ordinal INTEGER, Text TEXT, IsCurrent INTEGER, IsDeleted INTEGER);",
            []);
        _provider = new Lazy<EvaluationConfigurationProvider>(() => new EvaluationConfigurationProvider(
            NullLogger<EvaluationConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "workflow",
            "Evaluation", Writer(), Reader(), Queries(), new Mock<IServiceScopeFactory>(MockBehavior.Strict).Object));
    }

    /// <summary>Gets the message the store answers a refused read of descriptions with.</summary>
    public IGenericMessage ReadRefusal { get; } = new GenericMessage("the descriptions store refused the read");

    /// <summary>Gets or sets a value indicating whether the store refuses every read of descriptions.</summary>
    public bool ReadsRefused { get; set; }

    /// <summary>Gets how many reads of owned descriptions the provider asked for.</summary>
    public int OwnedReads { get; private set; }

    /// <summary>Gets the real evaluation provider.</summary>
    public EvaluationConfigurationProvider Provider => _provider.Value;

    /// <summary>Saves an evaluation's row and runs the provider's write observer, as a save does in its unit.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <returns>A task.</returns>
    public async Task Save(IEvaluationImplementationConfiguration evaluation)
    {
        Execute("DELETE FROM Evaluation WHERE Id = $id", [("$id", Key(evaluation.Id))]);
        Execute("INSERT INTO Evaluation VALUES ($id, $name)", [("$id", Key(evaluation.Id)), ("$name", evaluation.Name)]);
        var written = await Provider.Written(evaluation, null!, TestContext.Current.CancellationToken);
        Assert.True(written.IsSuccess, written.CurrentMessage);
    }

    /// <summary>Runs the provider's read observer over an evaluation, as a read that composes it does.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <returns>The read's answer.</returns>
    public Task<Result> Read(IEvaluationImplementationConfiguration evaluation) => Provider.Read([evaluation], null, TestContext.Current.CancellationToken);

    /// <summary>Runs the provider's removal of an evaluation's references, as a delete does before it retires the row.</summary>
    /// <param name="evaluationId">The evaluation.</param>
    /// <returns>A task.</returns>
    public async Task Remove(Guid evaluationId)
    {
        var removed = await Provider.RemoveReferences(evaluationId, null!, TestContext.Current.CancellationToken);
        Assert.True(removed.IsSuccess, removed.CurrentMessage);
    }

    /// <summary>The texts kept under a description type for the things an owner holds.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="type">The description type.</param>
    /// <returns>Each thing's name and text.</returns>
    public IReadOnlyList<(string Thing, string Text)> OwnedBy(Guid ownerId, string type) =>
        [.. Rows("SELECT ThingId, ThingName, OwnerId, OwnerName, Text FROM Description WHERE OwnerId = $owner AND DescriptionType = $type ORDER BY ThingName",
            [("$owner", Key(ownerId)), ("$type", type)]).Select(row => (row.ThingName, row.Text))];

    /// <summary>Gets how many descriptions are kept about a thing or owned by it, of any type.</summary>
    /// <param name="id">The thing.</param>
    /// <returns>The count.</returns>
    public int Of(Guid id) =>
        Rows("SELECT ThingId, ThingName, OwnerId, OwnerName, Text FROM Description WHERE ThingId = $id OR OwnerId = $id", [("$id", Key(id))]).Count;

    /// <summary>Searches the saved evaluations as a list search of the provider does: by name, or by a description of a type the provider declares.</summary>
    /// <param name="text">The text searched for.</param>
    /// <returns>The names of the evaluations found.</returns>
    public async Task<IReadOnlyList<string>> Search(string text)
    {
        var search = new DomainSearch(text, FilterOperators.ByName("Contains"));
        var described = await Queries().Matching(
            nameof(DomainConfiguration.Id), Provider.DescriptionType, Provider.ContainedDescriptionTypes, search, TestContext.Current.CancellationToken);
        Assert.True(described.IsSuccess, described.CurrentMessage);
        List<IFilterNode> any =
        [
            .. Provider.SearchedFields.Select(field => new FilterCondition { PropertyName = field, Operator = search.Match, Value = search.Text }),
            .. Assert.IsAssignableFrom<IReadOnlyList<IFilterNode>>(described.ShouldHaveSucceeded()),
        ];
        var query = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression { Root = new FilterGroup { Operator = LogicalOperator.Or, Nodes = any } },
            Ordering = new OrderingExpression { OrderedFields = [new OrderedField { PropertyName = "Name", Direction = SortDirections.ByName("Ascending") }] },
        };
        var translated = await new SqliteQueryTranslator().Translate(query, EvaluationContainer(), NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);
        Assert.True(translated.IsSuccess, translated.CurrentMessage);

        await using var command = Assert.IsAssignableFrom<SqliteCommand>(translated.ShouldHaveSucceeded());
        command.Connection = _connection;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        List<string> found = [];
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            found.Add(reader.GetString(reader.GetOrdinal("Name")));
        }

        return found;
    }

    /// <inheritdoc/>
    public void Dispose() => _connection.Dispose();

    private static string Key(Guid id) => id.ToString("D");

    private Mock<IDescriptionWriter> WriterMock()
    {
        var writer = new Mock<IDescriptionWriter>(MockBehavior.Strict);
        writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(Result<string>.Succeeded(Language));
        writer.Setup(w => w.Describe(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns((string type, string subType, Guid thingId, string thingName, string? text, ConfigurationWriteScope _, CancellationToken _) =>
            {
                Execute("DELETE FROM Description WHERE ThingId = $thing AND DescriptionType = $type", [("$thing", Key(thingId)), ("$type", type)]);
                Keep(type, subType, thingId, thingName, null, text);
                return Task.FromResult(Result.Succeeded());
            });
        writer.Setup(w => w.DescribeOwned(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DescriptionOwner>(), It.IsAny<IReadOnlyList<OwnedDescription>>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns((string type, string subType, DescriptionOwner owner, IReadOnlyList<OwnedDescription> things, ConfigurationWriteScope _, CancellationToken _) =>
            {
                Execute("DELETE FROM Description WHERE OwnerId = $owner AND DescriptionType = $type", [("$owner", Key(owner.Id)), ("$type", type)]);
                foreach (var thing in things)
                {
                    Keep(type, subType, thing.ThingId, thing.ThingName, owner, thing.Text);
                }

                return Task.FromResult(Result.Succeeded());
            });
        writer.Setup(w => w.DeleteAbout(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns((string type, Guid thingId, ConfigurationWriteScope _, CancellationToken _) =>
            {
                Execute("DELETE FROM Description WHERE ThingId = $thing AND DescriptionType = $type", [("$thing", Key(thingId)), ("$type", type)]);
                return Task.FromResult(Result.Succeeded());
            });
        writer.Setup(w => w.DeleteOwnedBy(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Returns((string type, Guid ownerId, ConfigurationWriteScope _, CancellationToken _) =>
            {
                Execute("DELETE FROM Description WHERE OwnerId = $owner AND DescriptionType = $type", [("$owner", Key(ownerId)), ("$type", type)]);
                return Task.FromResult(Result.Succeeded());
            });
        return writer;
    }

    private IDescriptionWriter Writer() => WriterMock().Object;

    private IDescriptionReader Reader()
    {
        var reader = new Mock<IDescriptionReader>(MockBehavior.Strict);
        reader.Setup(r => r.ReadOwnedBy(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .Returns((string type, string subType, IReadOnlyCollection<Guid> ownerIds, CancellationToken _) =>
            {
                OwnedReads++;
                if (ReadsRefused)
                {
                    return Task.FromResult<Result<IReadOnlyDictionary<Guid, DescriptionEntry>>>(Failure.From(ReadRefusal));
                }

                Dictionary<Guid, DescriptionEntry> read = [];
                foreach (var ownerId in ownerIds)
                {
                    foreach (var row in Rows(
                        "SELECT ThingId, ThingName, OwnerId, OwnerName, Text FROM Description WHERE OwnerId = $owner AND DescriptionType = $type AND DescriptionSubType = $sub",
                        [("$owner", Key(ownerId)), ("$type", type), ("$sub", subType)]))
                    {
                        read[row.ThingId] = new DescriptionEntry(
                            new DescriptionKey(type, subType, row.ThingId, Language), row.ThingName, new DescriptionOwner(ownerId, row.OwnerName), row.Text);
                    }
                }

                return Task.FromResult(Result<IReadOnlyDictionary<Guid, DescriptionEntry>>.Succeeded(read));
            });
        return reader.Object;
    }

    // The real description queries, as DescriptionSearchSqliteTests builds them: the reach setting states nothing, so the search reaches every description type it is given.
    private DescriptionQueries Queries()
    {
        var settings = new Mock<IInheritedSettings>(MockBehavior.Strict);
        settings
            .Setup(s => s.InForce(It.IsAny<SettingScope>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<EffectiveSetting>>.Succeeded([]));
        var scopes = new ServiceCollection().AddScoped(_ => settings.Object).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new DescriptionQueries(
            WriterMock().Object, new Mock<IDescriptionReader>(MockBehavior.Strict).Object, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object,
            scopes, new Mock<IAuthenticationContextAccessor>().Object, DescriptionServiceTypes.ByName("Default"), "Description");
    }

    private void Keep(string type, string subType, Guid thingId, string thingName, DescriptionOwner? owner, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        List<(string Name, object Value)> parameters =
        [
            ("$thing", Key(thingId)), ("$thingName", thingName), ("$type", type), ("$sub", subType), ("$language", Language), ("$text", text),
        ];
        if (owner is { } held)
        {
            parameters.Add(("$owner", Key(held.Id)));
            parameters.Add(("$ownerName", held.Name));
        }

        // A thing with no owner (the evaluation's own text) keeps NULL in both owner columns.
        Execute(
            owner is null
                ? "INSERT INTO Description VALUES ($thing, $thingName, NULL, NULL, $type, $sub, $language, 1, $text, 1, 0)"
                : "INSERT INTO Description VALUES ($thing, $thingName, $owner, $ownerName, $type, $sub, $language, 1, $text, 1, 0)",
            parameters);
    }

    private void Execute(string statement, IReadOnlyList<(string Name, object Value)> parameters)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = statement;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        command.ExecuteNonQuery();
    }

    private List<(Guid ThingId, string ThingName, string OwnerName, string Text)> Rows(string statement, IReadOnlyList<(string Name, object Value)> parameters)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = statement;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        using var reader = command.ExecuteReader();
        List<(Guid, string, string, string)> rows = [];
        while (reader.Read())
        {
            rows.Add((Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.IsDBNull(3) ? string.Empty : reader.GetString(3), reader.GetString(4)));
        }

        return rows;
    }

    // The evaluation table with the description table beside it in one store, as the related rows condition resolves it (the shape of DescriptionSearchSqliteTests).
    private static IDataContainer EvaluationContainer()
    {
        var path = new Mock<IDataNodePath>();
        var store = new Mock<IDataStore>();
        var evaluations = Container("Evaluation", path.Object, "Id", "Name");
        var descriptions = Container("Description", path.Object, "ThingId", "Text");
        path.Setup(p => p.Store).Returns(store.Object);
        path.Setup(p => p.Containers).Returns([evaluations, descriptions]);
        store.Setup(s => s.Paths).Returns([path.Object]);
        return evaluations;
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
}
