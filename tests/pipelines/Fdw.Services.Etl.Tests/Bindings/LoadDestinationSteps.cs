using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Pipelines.Loads;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Xunit;
using static Fdw.Services.Etl.Tests.Flow.FlowTestKit;
using static Fdw.Services.Etl.Tests.Pipelines.Loads.LoadTestDoubles;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of LoadDestinationProgress.feature and LoadDestinationUnmatchedKeys.feature (FDW-3785, FDW-3840, FDW-4957, FDW-4988, FDW-9639): a load
/// destination run in a flow over a connection that records each command, and what it reported it committed. They replace the xUnit cases of
/// FlowLoadDestinationProgressTests and FlowLoadDestinationUnmatchedKeysTests.
/// </summary>
[Binding]
internal sealed class LoadDestinationSteps
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 9, 10, 11, TimeSpan.Zero);

    private readonly Guid _store = Guid.NewGuid();
    private readonly List<string> _events = [];
    private readonly CommitFlowReporter _reporter = new();
    private IDictionary<string, object?>[] _players = [];
    private FlowLoadDestination? _destination;
    private RecordingConnection? _connection;
    private IGenericResult? _ran;
    private Exception? _refused;

    [Given("the players")]
    public void ThePlayers(DataTable players) => _players = [.. players.Rows.Select(row => Player(row["team"], row["name"]))];

    [Given("{int} players of the Chiefs")]
    public void PlayersOfTheChiefs(int count) => _players = [.. Enumerable.Range(1, count).Select(i => Player("Chiefs", $"Player {i}"))];

    [When("the players are inserted in a tracked run, reporting what was committed every {int} seconds")]
    public Task ThePlayersAreInserted(int seconds) => Load(replace: false, TimeSpan.FromSeconds(seconds), tracked: true);

    [When("the players replace the target in a tracked run, reporting what was committed every {int} seconds")]
    public Task ThePlayersReplaceTheTarget(int seconds) => Load(replace: true, TimeSpan.FromSeconds(seconds), tracked: true);

    [When("the players are inserted in an untracked run")]
    public Task ThePlayersAreInsertedUntracked() => Load(replace: false, TimeSpan.Zero, tracked: false);

    [When("a load destination is made to report what it committed every {int} seconds")]
    public void ALoadDestinationIsMade(int seconds)
        => _refused = Record.Exception(() => new FlowLoadDestination(
            "dst", PlayersExecutor(), "export", PlayersUnit("Insert"), null, new Dictionary<string, object?>(), Now, TimeSpan.FromSeconds(seconds)));

    [When("the customers are updated under the unmatched keys rule {string} with a sample of {int}")]
    public async Task TheCustomersAreUpdated(string rule, int sample)
    {
        _connection = new RecordingConnection("db", _events, answer: command => OneUnmatched(command, sample));
        var dataStores = DataStoreProviderOf(("Store", "dbo", "Customers", Container("Customers", _store)));
        var types = new TypeResolver(new Dictionary<Guid, IConnectionType> { [_store] = ConnectionType(["UnitOfWork"]) });
        var executor = new PipelineLoadExecutor(
            new LoadTargetResolver(null, dataStores.Object), ConnectionProviderOf((_store, _connection.Connection)).Object, types, NullLogger.Instance);
        _destination = new FlowLoadDestination("dst", executor, "load", CustomersUnit(rule, sample), null, new Dictionary<string, object?>(), Now, TimeSpan.Zero);
        await Run(Graph([FromRows("src", Customer("A", "Ann"), Customer("B", "Bo"), Customer("C", "Cy")), _destination], [Link("src", "dst")]), tracked: true);
    }

    [Then("the load succeeded")]
    [Then("the update succeeded")]
    public void TheLoadSucceeded()
    {
        var ran = Assert.IsAssignableFrom<IGenericResult>(_ran);
        Assert.True(ran.IsSuccess, ran.CurrentMessage);
    }

    [Then("{int} commits were reported")]
    public void CommitsWereReported(int count) => Assert.Equal(count, _reporter.Commits.Count);

    [Then("more than {int} commits were reported")]
    public void MoreThanCommitsWereReported(int count) => Assert.True(_reporter.Commits.Count > count, $"{_reporter.Commits.Count} commit(s) were reported");

    [Then("no commit was reported")]
    public void NoCommitWasReported() => Assert.Empty(_reporter.Commits);

    [Then("every commit reported is of {string}, with the target not emptied and the set not whole")]
    public void EveryCommitIsOf(string destination)
        => Assert.All(_reporter.Commits, commit => Assert.True(string.Equals(commit.Destination, destination, StringComparison.Ordinal) && !commit.TargetEmptied && !commit.WholeSet));

    [Then("no commit reported repeats to the same result")]
    public void NoCommitRepeats() => Assert.All(_reporter.Commits, commit => Assert.False(commit.RepeatsToSameResult));

    [Then("the first commit reported holds fewer rows than the second")]
    public void TheFirstHoldsFewer() => Assert.True(_reporter.Commits[0].RowsCommitted < _reporter.Commits[1].RowsCommitted);

    [Then("the last commit reported holds the rows the destination loaded")]
    public void TheLastHoldsTheRowsLoaded() => Assert.Equal(Destination().RowsLoaded, _reporter.Commits[^1].RowsCommitted);

    [Then("the first commit reported emptied the target with 0 rows")]
    public void TheFirstEmptiedTheTarget()
    {
        Assert.True(_reporter.Commits[0].TargetEmptied);
        Assert.Equal(0L, _reporter.Commits[0].RowsCommitted);
    }

    [Then("every commit reported says the target was emptied and repeats to the same result")]
    public void EveryCommitSaysEmptied() => Assert.All(_reporter.Commits, commit => Assert.True(commit.TargetEmptied && commit.RepeatsToSameResult));

    [Then("the target was emptied before any row was inserted")]
    public void TheTargetWasEmptiedFirst() => Assert.True(_events.IndexOf("exec:exports:Delete") < _events.IndexOf("exec:exports:Insert"));

    [Then("the destination loaded some rows")]
    public void TheDestinationLoadedSomeRows() => Assert.True(Destination().RowsLoaded > 0);

    [Then("the destination is refused: the interval is out of range")]
    public void TheDestinationIsRefused() => Assert.IsType<ArgumentOutOfRangeException>(_refused);

    [Then("the update failed, saying {string}")]
    [Then("the update's failure says {string}")]
    public void TheUpdateFailedSaying(string text)
    {
        var ran = Assert.IsAssignableFrom<IGenericResult>(_ran);
        Assert.True(ran.IsFailure);
        Assert.Contains(text, Assert.IsType<string>(ran.CurrentMessage), StringComparison.OrdinalIgnoreCase);
    }

    [Then("the store rolled back")]
    public void TheStoreRolledBack() => Assert.Contains("rollback:db", _events);

    [Then("the store did not commit")]
    public void TheStoreDidNotCommit() => Assert.DoesNotContain("commit:db", _events);

    [Then("the store committed {int} times")]
    public void TheStoreCommitted(int times) => Assert.Equal(times, _events.Count(logged => string.Equals(logged, "commit:db", StringComparison.Ordinal)));

    [Then("every command asked the store for a sample of {int} unmatched keys")]
    public void EveryCommandAskedForASample(int sample)
        => Assert.All(Assert.IsType<RecordingConnection>(_connection).Commands.OfType<IReportsUnmatchedKeys>(), command => Assert.Equal(sample, command.UnmatchedKeySample));

    [Then("the update destination loaded {int} rows")]
    public void TheUpdateDestinationLoaded(int rows) => Assert.Equal(rows, Destination().RowsLoaded);

    [Then("the last commit reported counts {int} unmatched keys")]
    public void TheLastCommitCounts(int keys) => Assert.Equal((long)keys, _reporter.Commits[^1].UnmatchedKeys);

    [Then("the last commit reported samples the keys {string}")]
    public void TheLastCommitSamples(string codes)
        => Assert.Equal(
            codes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Assert.IsAssignableFrom<IEnumerable<IReadOnlyDictionary<string, object?>>>(_reporter.Commits[^1].UnmatchedSample).Select(key => key["Code"] as string));

    [Then("the last commit reported samples no key")]
    public void TheLastCommitSamplesNoKey() => Assert.Empty(Assert.IsAssignableFrom<IEnumerable<IReadOnlyDictionary<string, object?>>>(_reporter.Commits[^1].UnmatchedSample));

    private static IDictionary<string, object?> Player(string team, string name) => Fields(("Team", team), ("Name", name));

    private static IDictionary<string, object?> Customer(string code, string name) => Fields(("Code", code), ("Name", name));

    private static LoadUnit PlayersUnit(string kind)
    {
        var step = new PipelineLoadStepConfiguration
        {
            Name = "load",
            Kind = kind,
            IsEnabled = true,
            Columns = string.Equals(kind, "Insert", StringComparison.Ordinal)
                ? [new PipelineLoadColumnConfiguration { Name = "Team", Role = "Write", ColumnName = "Team", Ordinal = 0 }, new PipelineLoadColumnConfiguration { Name = "Name", Role = "Write", ColumnName = "Name", Ordinal = 1 }]
                : [],
        };
        return LoadUnit.ForContainer("graph destination 'players'", LoadStepKinds.ByName(kind), step, "Exports", "exports", "Players");
    }

    private static LoadUnit CustomersUnit(string rule, int sample)
    {
        var row = new PipelineLoadStepConfiguration
        {
            Name = "dst",
            Kind = "Update",
            IsEnabled = true,
            UnmatchedKeysRule = rule,
            Columns =
            [
                new PipelineLoadColumnConfiguration { Name = "Key:Code", Role = "Key", ColumnName = "Code", Ordinal = 0 },
                new PipelineLoadColumnConfiguration { Name = "Write:Code", Role = "Write", ColumnName = "Code", Ordinal = 0 },
                new PipelineLoadColumnConfiguration { Name = "Write:Name", Role = "Write", ColumnName = "Name", Ordinal = 1 },
            ],
        };
        return LoadUnit.ForContainer("graph destination 'dst'", LoadStepKinds.ByName("Update"), row, "Store", "dbo", "Customers").WithUnmatchedKeySample(sample);
    }

    // The store's answer to a batch: its first key matched no row, sampled unless the sample size is 0.
    private static BulkWriteAnswer OneUnmatched(IDataCommand command, int sample)
    {
        var first = Assert.IsType<BulkUpdateCommand<IDictionary<string, object?>>>(command).Data.First();
        IReadOnlyList<IReadOnlyDictionary<string, object?>> keys = sample == 0 ? [] : [new Dictionary<string, object?> { ["Code"] = first["Code"] }];
        return new BulkWriteAnswer(1, 1, keys);
    }

    private PipelineLoadExecutor PlayersExecutor()
    {
        var connection = new RecordingConnection("exports", _events);
        var dataStores = DataStoreProviderOf(("Exports", "exports", "Players", Container("Players", _store)));
        var types = new TypeResolver(new Dictionary<Guid, IConnectionType> { [_store] = ConnectionType(AllCapabilities) });
        return new PipelineLoadExecutor(new LoadTargetResolver(null, dataStores.Object), ConnectionProviderOf((_store, connection.Connection)).Object, types, NullLogger.Instance);
    }

    private Task Load(bool replace, TimeSpan commitReportInterval, bool tracked)
    {
        _destination = new FlowLoadDestination(
            "dst", PlayersExecutor(), "export", PlayersUnit("Insert"), replace ? PlayersUnit("Truncate") : null, new Dictionary<string, object?>(), Now, commitReportInterval);
        return Run(Graph([FromRows("src", _players), _destination], [Link("src", "dst")]), tracked);
    }

    private async Task Run(FlowGraph graph, bool tracked)
    {
        var context = new FlowStepContext(new FlowVariables(), new FlowExecutor(), new FlowRunOptions { LinkCapacity = 2 }, null, null, tracked ? _reporter : null, null);
        _ran = await new FlowPipeline("run", [new FlowStageStep("flow", graph)]).Run(context, TestContext.Current.CancellationToken);
    }

    private FlowLoadDestination Destination() => Assert.IsType<FlowLoadDestination>(_destination);
}
