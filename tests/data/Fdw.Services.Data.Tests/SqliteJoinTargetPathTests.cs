using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Sqlite;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections.Sqlite;
using Fdw.Services.Data.Tests.Federation;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A join that states its target by name only, the FDW 1.8.0 form, is written as it was (FDW-8945): the translator does not look the target up in the store, so a store that
/// holds no path, or no path that holds the target, is not a refusal. A join that states a path is looked up in the store by that path's name.
/// </summary>
public sealed class SqliteJoinTargetPathTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    public async Task AJoinByNameInAStoreWithNoPathIsWrittenByNameAsInFdw180()
    {
        var lefts = Queried([]);

        var translated = await new SqliteQueryTranslator().Translate(ByName(), lefts, NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.HasSucceeded(out var command).ShouldBeTrue(translated.CurrentMessage);
        command.ShouldNotBeNull("the translation states no command").CommandText.ShouldContain("\"rights\"", Case.Sensitive);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    public async Task AJoinByNameToAContainerNoPathOfTheStoreHoldsIsWrittenByNameAsInFdw180()
    {
        var lefts = Queried([Path("main", [])]);

        var translated = await new SqliteQueryTranslator().Translate(ByName(), lefts, NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.HasSucceeded(out var command).ShouldBeTrue(translated.CurrentMessage);
        command.ShouldNotBeNull("the translation states no command").CommandText.ShouldContain("\"rights\"", Case.Sensitive);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    public async Task AJoinThatStatesAPathNoPathOfTheStoreIsNamedIsRefusedByTheMissingPath()
    {
        var lefts = Queried([Path(null, [Container("rights")])]);

        var translated = await new SqliteQueryTranslator().Translate(ByPath("main"), lefts, NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages.ShouldContain(message => string.Equals(message.Code, "CMDDATA-22042", StringComparison.Ordinal));
    }

    // FDW-9068: a translator's refusal writes its one line, with its cause, to the logger the caller passed.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW9068")]
    public async Task AJoinThatStatesAPathNoPathOfTheStoreIsNamedWritesExactlyOneLineWithThePath()
    {
        var lefts = Queried([Path(null, [Container("rights")])]);
        var lines = new CapturingLoggerFactory();

        var translated = await new SqliteQueryTranslator().Translate(ByPath("main"), lefts, lines.CreateLogger("Sqlite").ForOwner<SqliteQueryTranslator>(), TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        lines.Lines.Count.ShouldBe(1);
        lines.Lines.Single().ShouldContain("'main'", Case.Sensitive);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    public async Task AJoinThatStatesThePathTheStoreNamesIsWritten()
    {
        var lefts = Queried([Path("main", [Container("rights")])]);

        var translated = await new SqliteQueryTranslator().Translate(ByPath("main"), lefts, NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    public async Task AJoinThatStatesAPathThatHoldsNoSuchContainerIsRefusedWithThePathsThatDo()
    {
        var lefts = Queried([Path("main", [Container("rights")]), Path("other", [])]);

        var translated = await new SqliteQueryTranslator().Translate(ByPath("other"), lefts, NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages.ShouldContain(message => string.Equals(message.Code, "CMDDATA-22042", StringComparison.Ordinal));
        var refusal = translated.CurrentMessage.ShouldNotBeNull("the refusal states no message");
        refusal.ShouldContain("'other'");
        refusal.ShouldContain("[main]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    public async Task AJoinWhoseTargetHasTheNameOfTheQueriedContainerIsRefusedByName()
    {
        var lefts = Queried([Path("main", [Container("lefts")])]);
        var join = new QueryCommand<object>
        {
            Joins = [new JoinExpression { TargetContainerName = "lefts", TargetPathName = "main", JoinType = "Inner", JoinConditions = [("LeftKey", "RightKey")] }],
        };

        var translated = await new SqliteQueryTranslator().Translate(join, lefts, NullLogger<SqliteQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages.ShouldContain(message => string.Equals(message.Code, "CMDDATA-22040", StringComparison.Ordinal));
    }

    private static QueryCommand<object> ByName() =>
        new() { Joins = [new JoinExpression { TargetContainerName = "rights", JoinType = "Inner", JoinConditions = [("LeftKey", "RightKey")] }] };

    private static QueryCommand<object> ByPath(string path) =>
        new() { Joins = [new JoinExpression { TargetContainerName = "rights", TargetPathName = path, JoinType = "Inner", JoinConditions = [("LeftKey", "RightKey")] }] };

    // The queried container, in a store whose paths are the ones given; it is held by a path of its own, which the store does not list.
    private static IDataContainer Queried(IReadOnlyList<IDataNodePath> storePaths)
    {
        var lefts = Container("lefts");
        var store = new Mock<IDataStore>();
        store.Setup(s => s.Name).Returns("Store");
        store.Setup(s => s.Paths).Returns(storePaths);
        var queriedPath = new Mock<IDataNodePath>();
        queriedPath.Setup(p => p.Store).Returns(store.Object);
        queriedPath.Setup(p => p.Containers).Returns([lefts]);
        Mock.Get(lefts).Setup(c => c.Parent).Returns(queriedPath.Object);
        return lefts;
    }

    // A path of the store that holds the containers given; a path with no name states none, as a mock that was never told one.
    private static IDataNodePath Path(string? name, IReadOnlyList<IDataContainer> containers)
    {
        var path = new Mock<IDataNodePath>();
        if (name is not null)
            path.Setup(p => p.Name).Returns(name);

        path.Setup(p => p.Containers).Returns(containers);
        foreach (var container in containers)
            Mock.Get(container).Setup(c => c.Parent).Returns(path.Object);

        return path.Object;
    }

    private static IDataContainer Container(string name)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns("LeftKey");
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns([field.Object]);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns([field.Object]);

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.Metadata).Returns(new Dictionary<string, object>(StringComparer.Ordinal));
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());
        container.Setup(c => c.ReferencingKeys).Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
        var storage = container.As<IStorageContainer>();
        storage.Setup(c => c.Name).Returns(name);
        storage.Setup(c => c.Path).Returns(new SqliteDatabasePath(name));
        return container.Object;
    }
}
