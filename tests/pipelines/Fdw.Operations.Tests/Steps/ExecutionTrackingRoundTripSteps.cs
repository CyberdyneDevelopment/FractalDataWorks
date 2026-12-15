using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
    };

    private readonly TrackingRoundTripStore _store = new();
    private readonly CapturingLogger _log = new();
    private ExecutionItem? _job;
    private int _attempts;
    private HeldExecutionItem? _heldJob;
    private HeldExecutionItem? _heldStage;
    private IGenericResult<HeldExecutionItem>? _answer;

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
        _answer = await Tracker().Hold(_job!.Id, TestContext.Current.CancellationToken);
        _heldJob = Assert.IsType<HeldExecutionItem>(_answer.Value);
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

    [Given("another writer gets ahead of the next {int} event inserts")]
    public void AnotherWriterGetsAhead(int inserts) => _store.RivalInserts = inserts;

    [When("the held stage is closed {string} with the code {string}")]
    public Task TheHeldStageIsClosed(string state, string code) => Close(state, code, DateTimeOffset.UtcNow);

    [When("the held stage is closed {string} with the code {string}, having ended {int} seconds after it started")]
    public Task TheHeldStageIsClosedAt(string state, string code, int seconds) => Close(state, code, Stage().StartedAt!.Value.AddSeconds(seconds));

    [When("the held stage is closed {string} with the code {string} and no end time")]
    public Task TheHeldStageIsClosedWithNoEndTime(string state, string code) => Close(state, code, default);

    [When("{int} event(s) is/are recorded on the held stage")]
    public async Task EventsAreRecordedOnTheStage(int count)
    {
        _answer = await Record(_heldStage!, count);
        _heldStage = _answer.IsSuccess ? _answer.Value : _heldStage;
    }

    [When("{int} events are recorded on the held job")]
    public async Task EventsAreRecordedOnTheJob(int count)
    {
        _answer = await Record(_heldJob!, count);
        _heldJob = _answer.IsSuccess ? _answer.Value : _heldJob;
    }

    [Then("the tracker answers a success")]
    public void TheAnswerIsASuccess() => Assert.True(_answer!.IsSuccess, _answer.CurrentMessage);

    [Then("the tracker refuses it with the code {string}")]
    public void TheAnswerIsAFailure(string code)
    {
        Assert.True(_answer!.IsFailure);
        Assert.Contains(_answer.Messages, message => string.Equals(message.Code, code, StringComparison.Ordinal));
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
        var resolved = DeclaredSetting.Count(OperationsServiceTypes.ByName("Default"), key, NullLogger.Instance);
        Assert.True(resolved.IsSuccess);
        Assert.Equal(value, resolved.Value);
    }

    private async Task Close(string state, string code, DateTimeOffset completedAt)
    {
        _store.Recount();
        _answer = await Tracker().Close(_heldStage!, ExecutionStateTypes.ByName(state), completedAt, code, "the step ended", TestContext.Current.CancellationToken);
        _heldStage = _answer.IsSuccess ? _answer.Value : _heldStage;
    }

    private async Task Create(Guid id, string name, IExecutionStateType state)
    {
        _store.Recount();
        _answer = await Tracker().CreateItem(new ExecutionItemStart(id, ExecutionItemTypes.Stage, name, state) { Actor = "Flow" }, _heldJob, TestContext.Current.CancellationToken);
        _heldStage = _answer.IsSuccess ? _answer.Value : null;
    }

    private Task<IGenericResult<HeldExecutionItem>> Record(HeldExecutionItem item, int count)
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
