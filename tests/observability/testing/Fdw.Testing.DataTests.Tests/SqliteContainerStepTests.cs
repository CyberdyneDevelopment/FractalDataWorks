using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Sqlite;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sqlite;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Testing.DataTests.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using IDataField = Fdw.Data.Abstractions.IDataField;

namespace Fdw.Testing.DataTests.Tests;

/// <summary>
/// The steps that read a container by its address (FDW-9948), over a real SQLite database: the pages of a stable read, written by the SQLite
/// translator. Orders holds one row more than a page, so a step that stopped at the first page would miss the last row.
/// </summary>
public sealed class SqliteContainerStepTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = _connection.CreateCommand();
        // The last order repeats the first one's Code as a row that is no longer current, has no Region, and is of a customer nobody holds.
        command.CommandText = """
            CREATE TABLE Customers (RowId INTEGER PRIMARY KEY, Name TEXT);
            CREATE TABLE Orders (RowId INTEGER PRIMARY KEY, Code TEXT, Region TEXT, CustomerRowId INTEGER, CustomerNumber INTEGER, IsCurrent INTEGER, IsDeleted INTEGER);
            INSERT INTO Customers VALUES (1, 'a'), (2, 'b');
            WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < $page)
            INSERT INTO Orders SELECT i, 'c' || i, 'west', 1 + i % 2, 1, 1, 0 FROM n;
            INSERT INTO Orders VALUES ($page + 1, 'c1', NULL, NULL, 9, 0, 0);
            """;
        command.Parameters.AddWithValue("$page", DataGatewayServiceTypes.StableReadPageSize);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    [Theory]
    [InlineData("no two rows of the container \"Shop/main/Orders\" share \"RowId\"", "Passed")]
    [InlineData("no two rows of the container \"Shop/main/Orders\" that match IsCurrent == true AND IsDeleted == false share \"Code\"", "Passed")]
    [InlineData("no two rows of the container \"Shop/main/Orders\" share \"Code\"", "Failed")]
    [InlineData("no row of the container \"Shop/main/Orders\" is empty in \"Code\"", "Passed")]
    [InlineData("no row of the container \"Shop/main/Orders\" is empty in \"Region\"", "Failed")]
    [InlineData("every \"CustomerRowId\" of the container \"Shop/main/Orders\" is held by \"RowId\" of the container \"Shop/main/Customers\"", "Passed")]
    [InlineData("every \"CustomerNumber\" of the container \"Shop/main/Orders\" is held by \"RowId\" of the container \"Shop/main/Customers\"", "Failed")]
    public async Task AStepReadsEveryPageOfTheContainer(string step, string outcome)
    {
        var gateway = new Mock<IDataGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken token) =>
            {
                var container = Container(target.Container);
                return StableRead.OpenContainer(
                    command, container, Mock.Of<IDataConnection>(), (page, ct) => ReadPage(page, container, ct), target.Container,
                    NullLogger<SqliteContainerStepTests>.Instance, token);
            });
        var document = DataTestFeatureReader.Read(
            DataTestVocabulary.FromKeywords(NullLogger<SqliteContainerStepTests>.Instance).ShouldHaveSucceeded(),
            new DataTestSource("steps.feature", "Feature: f\n  Scenario: s\n    Then " + step + "\n", "en"), NullLogger<SqliteContainerStepTests>.Instance);
        document.IsSuccess.ShouldBeTrue(document.CurrentMessage);

        var ran = await DataTestScenarioRunner.Run(
            document.ShouldHaveSucceeded().Pickles.Single(),
            new DataTestRunContext(gateway.Object, Mock.Of<IDataSetConfigurationProvider>(), Mock.Of<IConnectionConfigurationProvider>(), TimeProvider.System),
            TestContext.Current.CancellationToken);

        ran.Outcome.Name.ShouldBe(outcome, ran.Steps[0].Reason);
        if (string.Equals(outcome, "Failed", StringComparison.Ordinal))
            ran.Steps[0].Reason.ShouldNotBeNull().ShouldContain("Orders");
    }

    private async Task<Result<IEnumerable<Dictionary<string, object?>>>> ReadPage(
        IDataCommand page, IDataContainer container, CancellationToken cancellationToken)
    {
        var translated = await new SqliteQueryTranslator().Translate(
            (QueryCommand<Dictionary<string, object?>>)page, (IStorageContainer)container, NullLogger<SqliteContainerStepTests>.Instance, cancellationToken);
        translated.HasSucceeded(out var translatedValue).ShouldBeTrue(translated.CurrentMessage);
        await using var command = translatedValue.ShouldNotBeNull();
        command.Connection = _connection;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync(cancellationToken))
            rows.Add(Enumerable.Range(0, reader.FieldCount).ToDictionary(
                reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i), StringComparer.OrdinalIgnoreCase));

        return Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(rows);
    }

    private static IDataContainer Container(string name)
    {
        IField[] fields = string.Equals(name, "Orders", StringComparison.Ordinal)
            ? [Field("RowId"), Field("Code"), Field("Region"), Field("CustomerRowId"), Field("CustomerNumber"), Field("IsCurrent"), Field("IsDeleted")]
            : [Field("RowId"), Field("Name")];
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields);
        var key = new Mock<IContainerKey>();
        key.Setup(k => k.KeyType).Returns(new PrimaryKeyType());
        key.Setup(k => k.KeyFields).Returns([Mock.Of<IContainerKeyField>(field => field.LocalField == (IDataField)fields[0])]);

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.Metadata).Returns(new Dictionary<string, object>(StringComparer.Ordinal));
        container.Setup(c => c.Keys).Returns(new List<IContainerKey> { key.Object });
        var storage = container.As<IStorageContainer>();
        storage.Setup(c => c.Name).Returns(name);
        storage.Setup(c => c.Path).Returns(new SqliteDatabasePath(name));
        return container.Object;
    }

    private static IField Field(string name)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns(name);
        field.As<IDataField>().Setup(f => f.Name).Returns(name);
        return field.Object;
    }
}
