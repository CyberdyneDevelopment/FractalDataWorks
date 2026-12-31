using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of ExecutionTrackingRoundTrips.feature: the real <see cref="ExecutionTrackingService"/> acting for the system over
/// <see cref="TrackingRoundTripStore"/>, which counts each call of the gateway (FDW-9639).
/// </summary>
[Binding]
internal sealed class ExecutionTrackingRoundTripSteps
{
    private static readonly Guid TenantA = Guid.Parse("0a000000-0000-0000-0000-00000000000a");

    private static readonly Dictionary<string, int> LogLines = new(StringComparer.Ordinal)
    {
        ["ExecutionStateMoved"] = 49639,
        ["ExecutionEventNumberTaken"] = 49640,
        ["ExecutionEventNumbersSpent"] = 49641,
        ["ExecutionRecordsWrittenAgain"] = 49642,
    };

    private readonly TrackingRoundTripStore _store = new();
    private readonly CapturingLogger _log = new();
    private ExecutionItem? _job;
    private int _attempts;
    private HeldExecutionItem? _heldJob;
    private HeldExecutionItem? _heldStage;
    private Result? _answer;

    // The stages a table of records names, by name; "load" is the held stage once it is created.
    private readonly Dictionary<string, Guid> _stages = new(StringComparer.Ordinal);

    [Given("the store holds a running job of tenant A")]
    public void TheStoreHoldsARunningJob()
    {
        var id = Guid.CreateVersion7();
        _job = new ExecutionItem { Id = id, RootExecutionItemId = id, ItemType = "Job", Name = "Run", State = "Running", TenantId = TenantA, StartedAt = DateTimeOffset.UtcNow };
        _store.Items[id] = _job;
    }

    [Given("the tracker writes a batch of events at most {int} times")]
    public void TheTrackerWritesAtMost(int attempts) => _attempts = attempts;

    [Given("the system holds the job")]
    [When("the system holds the job")]
    public async Task TheSystemHoldsTheJob()
    {
        _store.Recount();
        var held = await Tracker().Hold(_job!.Id, TestContext.Current.CancellationToken);
        _answer = held.WithoutValue();
        _heldJob = Assert.IsType<HeldExecutionItem>(held.ShouldHaveSucceeded());
    }

    [Given("a stage {string} is created Running under the held job")]
    [When("a stage {string} is created Running under the held job")]
    public Task AStageIsCreatedRunning(string name) => Create(Guid.CreateVersion7(), name, ExecutionStateTypes.Running);

    [When("a stage {string} is created Running under the held job with the Id {string}")]
    public Task AStageIsCreatedWithTheId(string name, string id) => Create(Guid.Parse(id), name, ExecutionStateTypes.Running);

    [When("a stage {string} is created {string} under the held job")]
    public Task AStageIsCreatedIn(string name, string state) => Create(Guid.CreateVersion7(), name, ExecutionStateTypes.ByName(state));

    [Given("another writer moved the stage to {string}")]
    public void AnotherWriterMovedTheStage(string state) => _store.Items[_heldStage!.Item.Id].State = state;

    [Given("another writer gets ahead of the next {int} event insert(s)")]
    public void AnotherWriterGetsAhead(int inserts) => _store.RivalInserts = inserts;

    [Given("the store ends the next {int} event insert(s) as a deadlock victim")]
    public void TheStoreEndsInsertsAsVictims(int inserts) => _store.VictimInserts = inserts;

    [Given("the store refuses the next commit as a deadlock victim")]
    public void TheStoreRefusesACommit() => _store.VictimCommits = 1;

    [When("a run {string} is written with an own row of its caller")]
    public async Task ARunIsWrittenWithAnOwnRow(string name)
    {
        _store.Recount();
        var id = Guid.CreateVersion7();
        _stages[name] = id;
        var write = ExecutionItemWrite.Starting(new ExecutionItemStart(id, ExecutionItemTypes.Job, name, ExecutionStateTypes.Scheduled) { TenantId = TenantA, SubjectId = Guid.CreateVersion7() }, null);
        _answer = (await Tracker().Write(
            write,
            async (unit, token) => (await unit.Execute<int>(
                new InsertCommand<TrackingRoundTripStore.OwnRow>(new TrackingRoundTripStore.OwnRow(id)), new DataStoreTarget("OpsDb", "ops", "OwnRow"), token)).WithoutValue(),
            TestContext.Current.CancellationToken)).WithoutValue();
    }

    [Then("the store keeps {int} own row(s), for the run {string}")]
    public void TheStoreKeepsOwnRows(int rows, string name)
    {
        Assert.Equal(rows, _store.OwnRows.Count);
        Assert.All(_store.OwnRows, row => Assert.Equal(_stages[name], row.ItemId));
    }

    [When("the held stage is closed {string} with the code {string}")]
    public Task TheHeldStageIsClosed(string state, string code) => Close(state, code, DateTimeOffset.UtcNow);

    [When("the held stage is closed {string} with the code {string}, having ended {int} seconds after it started")]
    public Task TheHeldStageIsClosedAt(string state, string code, int seconds) => Close(state, code, Stage().StartedAt!.Value.AddSeconds(seconds));

    [When("the held stage is closed {string} with the code {string} and no end time")]
    public Task TheHeldStageIsClosedWithNoEndTime(string state, string code) => Close(state, code, default);

    [When("{int} event(s) is/are recorded on the held stage")]
    public async Task EventsAreRecordedOnTheStage(int count)
    {
        var recorded = await Record(_heldStage!, count);
        _answer = recorded.WithoutValue();
        _heldStage = recorded.HasSucceeded(out var recordedValue) ? recordedValue : _heldStage;
    }

    [When("{int} events are recorded on the held job")]
    public async Task EventsAreRecordedOnTheJob(int count)
    {
        var recorded = await Record(_heldJob!, count);
        _answer = recorded.WithoutValue();
        _heldJob = recorded.HasSucceeded(out var recordedValue) ? recordedValue : _heldJob;
    }

    [Given("another writer moves the job to {string} right after the tracker reads it")]
    public void AnotherWriterMovesTheJobAfterTheRead(string state) => _store.AfterNextItemRead = () => _store.Items[_job!.Id].State = state;

    [When("the system moves the job to {string} by its Id")]
    public async Task TheSystemMovesTheJobByItsId(string state)
    {
        _store.Recount();
        _answer = await Tracker().TransitionState(_job!.Id, ExecutionStateTypes.ByName(state), "moved", "Ops", TestContext.Current.CancellationToken);
    }

    [When("the system ends the job {string} by its Id with the code {string}")]
    public async Task TheSystemEndsTheJobByItsId(string state, string code)
    {
        _store.Recount();
        _answer = await Tracker().Close(_job!.Id, ExecutionStateTypes.ByName(state), code, "the run ended", TestContext.Current.CancellationToken);
    }

    [When("the system records the event {string} on the job by its Id")]
    public async Task TheSystemRecordsAnEventByItsId(string type)
    {
        _store.Recount();
        _answer = (await Tracker().RecordEvent(_job!.Id, type, "noted", null, "Ops", TestContext.Current.CancellationToken)).WithoutValue();
    }

    [When("the system creates a workflow {string} of tenant A by type and name")]
    public async Task TheSystemCreatesAWorkflow(string name)
    {
        _store.Recount();
        var created = await Tracker().CreateItem(ExecutionItemTypes.Workflow, name, TenantA, null, null, cancellationToken: TestContext.Current.CancellationToken);
        _answer = created.WithoutValue();
        if (created.HasSucceeded(out var workflow))
            _stages[name] = workflow!.Id;
    }

    [When("these records are written in one batch:")]
    public async Task TheseRecordsAreWrittenInOneBatch(DataTable records)
    {
        _store.Recount();
        List<ExecutionItemWrite> writes = [];
        foreach (var row in records.Rows)
        {
            var stage = row["stage"];
            ExecutionItemWrite write;
            if (row["record"] == "starts")
            {
                var start = StartOf(stage);
                write = row["under"] == "the job" ? ExecutionItemWrite.Starting(start, _heldJob) : ExecutionItemWrite.StartingUnder(start, _stages[row["under"]]);
            }
            else
            {
                write = ExecutionItemWrite.Changing(_heldStage!);
            }

            writes.Add(write with { Events = Entries(int.Parse(row["events"], CultureInfo.InvariantCulture)), End = EndOf(row["ends"]) });
        }

        _answer = (await Tracker().Write(writes, TestContext.Current.CancellationToken)).WithoutValue();
    }

    [When("these records are written one at a time:")]
    public async Task TheseRecordsAreWrittenOneAtATime(DataTable records)
    {
        _store.Recount();
        Dictionary<string, HeldExecutionItem> held = new(StringComparer.Ordinal) { ["load"] = _heldStage!, ["the job"] = _heldJob! };
        foreach (var row in records.Rows)
        {
            var stage = row["stage"];
            if (row["record"] == "starts")
                held[stage] = Assert.IsType<HeldExecutionItem>((await Tracker().CreateItem(StartOf(stage), held[row["under"]], TestContext.Current.CancellationToken)).ShouldHaveSucceeded());

            if (int.Parse(row["events"], CultureInfo.InvariantCulture) is var count and > 0)
                held[stage] = Assert.IsType<HeldExecutionItem>((await Tracker().RecordEvents(held[stage], Entries(count), TestContext.Current.CancellationToken)).ShouldHaveSucceeded());

            var end = EndOf(row["ends"])!;
            held[stage] = Assert.IsType<HeldExecutionItem>(
                (await Tracker().Close(held[stage], end.FinalState, end.CompletedAt, end.ResultCode, end.ResultMessage, TestContext.Current.CancellationToken)).ShouldHaveSucceeded());
        }
    }

    [Then("the job is stored {string}")]
    public void TheJobIsStored(string state) => Assert.Equal(state, _store.Items[_job!.Id].State);

    [Then("the job is stored {string} with the code {string} and an end time")]
    public void TheJobIsStoredEnded(string state, string code)
    {
        var job = _store.Items[_job!.Id];
        Assert.Equal(state, job.State);
        Assert.Equal(code, job.ResultCode);
        Assert.Equal("the run ended", job.ResultMessage);
        Assert.NotNull(job.CompletedAt);
        Assert.Equal(TenantA, job.TenantId);
    }

    [Then("the job's events are {string}, numbered from {int}")]
    public void TheJobsEventsAre(string types, int first) => EventsAre(_job!.Id, types, first);

    [Then("the job holds no event")]
    public void TheJobHoldsNoEvent() => Assert.DoesNotContain(_store.Events, e => e.ExecutionItemId == _job!.Id);

    [Then("the workflow {string} is stored with the events {string}, numbered from {int}")]
    public void TheWorkflowIsStored(string name, string types, int first)
    {
        var workflow = _store.Items[_stages[name]];
        Assert.Equal(TenantA, workflow.TenantId);
        Assert.Equal(workflow.Id, workflow.RootExecutionItemId);
        EventsAre(workflow.Id, types, first);
    }

    [Then("the stage {string} is stored {string} under {string} with the events {string}, numbered from {int}")]
    public void TheNamedStageIsStored(string name, string state, string under, string types, int first)
    {
        var stage = _store.Items[_stages[name]];
        Assert.Equal(state, stage.State);
        Assert.Equal(state, stage.ResultCode);
        Assert.NotNull(stage.StartedAt);
        Assert.NotNull(stage.CompletedAt);
        Assert.Equal(under == "the job" ? _job!.Id : _stages[under], stage.ParentExecutionItemId);
        Assert.Equal(_job!.RootExecutionItemId, stage.RootExecutionItemId);
        Assert.Equal(TenantA, stage.TenantId);
        EventsAre(stage.Id, types, first);
    }

    [Then("no stage {string} is stored")]
    public void NoStageIsStored(string name) => Assert.DoesNotContain(_store.Items.Values, item => string.Equals(item.Name, name, StringComparison.Ordinal));

    [Then(@"^the last insert held (\d+) events$")]
    public void TheLastInsertHeldEvents(int count) => Assert.Equal(count, _store.EventInserts[^1].Count);

    [Then("the tracker answers a success")]
    public void TheAnswerIsASuccess() => Assert.True(Assert.IsType<Result>(_answer).IsSuccess, Assert.IsType<Result>(_answer).CurrentMessage);

    [Then("the tracker refuses it with the code {string}")]
    public void TheAnswerIsAFailure(string code)
    {
        Assert.True(Assert.IsType<Result>(_answer).IsFailure);
        Assert.Contains(Assert.IsType<Result>(_answer).Messages, message => string.Equals(message.Code, code, StringComparison.Ordinal));
    }

    [Then(@"^the tracker made (\d+) reads?, began (\d+) transactions?, made (\d+) writes? and committed (\d+) times?$")]
    public void TheTrackerMade(int reads, int begun, int writes, int commits)
    {
        Assert.Equal(reads, _store.Reads);
        Assert.Equal(begun, _store.Begun);
        Assert.Equal(writes, _store.Writes);
        Assert.Equal(commits, _store.Commits);
    }

    [Then(@"^the tracker began (\d+) transactions? and committed (\d+) times?$")]
    public void TheTrackerBegan(int begun, int commits)
    {
        Assert.Equal(begun, _store.Begun);
        Assert.Equal(commits, _store.Commits);
    }

    [Then("the held job does not know its next event number")]
    public void TheHeldJobDoesNotKnowItsNextNumber() => Assert.Null(_heldJob!.NextSequence);

    [Then("the held stage takes {int} as its next event number")]
    public void TheHeldStageTakes(int next) => Assert.Equal(next, _heldStage!.NextSequence);

    [Then("the stage is stored Running with a start time, under the job, in tenant A")]
    public void TheStageIsStoredRunning()
    {
        var stage = Stage();
        Assert.Equal(ExecutionStateTypes.Running.Name, stage.State);
        Assert.NotNull(stage.StartedAt);
        Assert.Equal(_job!.Id, stage.ParentExecutionItemId);
        Assert.Equal(_job.RootExecutionItemId, stage.RootExecutionItemId);
        Assert.Equal(TenantA, stage.TenantId);
    }

    [Then("the stage is stored {string} with the code {string}, an end time and a duration")]
    public void TheStageIsStoredEnded(string state, string code)
    {
        var stage = Stage();
        Assert.Equal(state, stage.State);
        Assert.Equal(code, stage.ResultCode);
        Assert.Equal("the step ended", stage.ResultMessage);
        Assert.NotNull(stage.CompletedAt);
        Assert.NotNull(stage.DurationMs);
    }

    [Then("the stage is stored ended {int} seconds after it started, with a duration of {int} milliseconds")]
    public void TheStageIsStoredEndedAt(int seconds, long duration)
    {
        var stage = Stage();
        Assert.Equal(stage.StartedAt!.Value.AddSeconds(seconds), stage.CompletedAt);
        Assert.Equal(duration, stage.DurationMs);
    }

    [Then("the stage is stored {string} with no code")]
    public void TheStageIsStoredWithNoCode(string state)
    {
        var stage = Stage();
        Assert.Equal(state, stage.State);
        Assert.Null(stage.ResultCode);
    }

    [Then("the stage's events are {string}, numbered from {int}")]
    public void TheStagesEventsAre(string types, int first)
    {
        var events = _store.Events.Where(e => e.ExecutionItemId == _heldStage!.Item.Id).OrderBy(e => e.SequenceNumber).ToList();
        Assert.Equal(types.Split(',', StringSplitOptions.TrimEntries), events.Select(e => e.EventType));
        Assert.Equal(Enumerable.Range(first, events.Count), events.Select(e => e.SequenceNumber));
    }

    [Then(@"^the last insert held (\d+) events? numbered from (\d+)$")]
    public void TheLastInsertHeld(int count, int first)
    {
        var inserted = _store.EventInserts[^1];
        Assert.Equal(count, inserted.Count);
        Assert.Equal(Enumerable.Range(first, count), inserted.Select(e => e.SequenceNumber));
    }

    [Then("the stage holds no event of type {string}")]
    public void TheStageHoldsNoEventOfType(string type)
        => Assert.DoesNotContain(_store.Events, e => e.ExecutionItemId == _heldStage!.Item.Id && string.Equals(e.EventType, type, StringComparison.Ordinal));

    [Then("the stage is stored with the Id {string}")]
    public void TheStageIsStoredWithTheId(string id) => Assert.True(_store.Items.ContainsKey(Guid.Parse(id)));

    [Then("the held stage has the Id {string}")]
    public void TheHeldStageHasTheId(string id) => Assert.Equal(Guid.Parse(id), _heldStage!.Item.Id);

    [Then("the tracker logged {string} once, at {word}")]
    public void TheTrackerLoggedOnce(string line, string level) => Logged(line, 1, level);

    [Then("the tracker logged {string} {int} times, at {word}")]
    public void TheTrackerLogged(string line, int count, string level) => Logged(line, count, level);

    [Then("the Operations option resolves {string} to {int}")]
    public static void TheOptionResolves(string key, int value)
    {
        Assert.Equal(DefaultOperationsServiceType.ExecutionEventAttempts, key);
        var resolved = DeclaredSetting.Count(OperationsServiceTypes.ByName("Default"), key, NullLogger<ExecutionTrackingRoundTripSteps>.Instance);
        Assert.True(resolved.IsSuccess);
        Assert.Equal(value, resolved.ShouldHaveSucceeded());
    }

    private static IReadOnlyList<ExecutionEventEntry> Entries(int count)
        => [.. Enumerable.Range(1, count).Select(n => new ExecutionEventEntry("Step", $"Step {n}", null, "Flow"))];

    private static ExecutionItemEnd? EndOf(string state)
        => string.IsNullOrEmpty(state) ? null : new ExecutionItemEnd(ExecutionStateTypes.ByName(state), DateTimeOffset.UtcNow, state, "the step ended");

    private ExecutionItemStart StartOf(string stage)
    {
        var id = Guid.CreateVersion7();
        _stages[stage] = id;
        return new ExecutionItemStart(id, ExecutionItemTypes.Stage, stage, ExecutionStateTypes.Running) { Actor = "Flow" };
    }

    private void EventsAre(Guid item, string types, int first)
    {
        var events = _store.Events.Where(e => e.ExecutionItemId == item).OrderBy(e => e.SequenceNumber).ToList();
        Assert.Equal(types.Split(',', StringSplitOptions.TrimEntries), events.Select(e => e.EventType));
        Assert.Equal(Enumerable.Range(first, events.Count), events.Select(e => e.SequenceNumber));
    }

    private async Task Close(string state, string code, DateTimeOffset completedAt)
    {
        _store.Recount();
        var closed = await Tracker().Close(_heldStage!, ExecutionStateTypes.ByName(state), completedAt, code, "the step ended", TestContext.Current.CancellationToken);
        _answer = closed.WithoutValue();
        _heldStage = closed.HasSucceeded(out var closedValue) ? closedValue : _heldStage;
    }

    private async Task Create(Guid id, string name, IExecutionStateType state)
    {
        _store.Recount();
        var created = await Tracker().CreateItem(new ExecutionItemStart(id, ExecutionItemTypes.Stage, name, state) { Actor = "Flow" }, _heldJob, TestContext.Current.CancellationToken);
        _answer = created.WithoutValue();
        _heldStage = created.HasSucceeded(out var createdValue) ? createdValue : null;
        if (_heldStage is not null)
            _stages[name] = id;
    }

    private Task<Result<HeldExecutionItem>> Record(HeldExecutionItem item, int count)
    {
        _store.Recount();
        return Tracker().RecordEvents(
            item, [.. Enumerable.Range(1, count).Select(n => new ExecutionEventEntry("Step", $"Step {n}", null, "Flow"))], TestContext.Current.CancellationToken);
    }

    private ExecutionItem Stage() => _store.Items[_heldStage!.Item.Id];

    private void Logged(string line, int count, string level)
    {
        var lines = _log.Entries.Where(entry => entry.Event.Id == LogLines[line]).ToList();
        Assert.Equal(count, lines.Count);
        Assert.All(lines, logged => Assert.Equal(Enum.Parse<LogLevel>(level), logged.Level));
    }

    private ExecutionTrackingService Tracker()
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(new SystemAuthenticationContext());
        var loggers = new Mock<ILoggerFactory>();
        loggers.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(_log);
        return new ExecutionTrackingService(
            new GatewayProvider(_store.Gateway), loggers.Object, accessor.Object, new ExecutionReachStore().Scopes(accessor.Object), "OpsDb", _attempts);
    }

    private sealed class GatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }
}
