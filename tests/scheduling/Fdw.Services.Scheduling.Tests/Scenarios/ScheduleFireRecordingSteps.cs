using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Execution.Abstractions.OptionTypes;
using Fdw.Services.Execution.Abstractions.OptionTypes.States;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Execution;
using Fdw.Services.Scheduling.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Scheduling.Tests.Scenarios;

/// <summary>
/// The steps of ScheduleFireRecording.feature (FDW-9505, FDW-9493): the real recorder over a tracker and a data gateway that remember what they were asked.
/// </summary>
[Binding]
internal sealed class ScheduleFireRecordingSteps
{
    private static readonly Guid FireItemId = Guid.Parse("92420000-0000-0000-0000-0000000000f1");

    // The outcomes a scenario states, by the name the feature gives them.
    private static readonly Dictionary<string, IProcessState> Outcomes = new(StringComparer.Ordinal)
    {
        ["Completed"] = new Completed(),
        ["Failed"] = new Failed(),
    };

    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly Mock<IDataGateway> _gateway = new();
    private readonly Mock<ILogger<ScheduleFireRecorder>> _logger = new();
    private ScheduleFire? _fire;
    private Result<Guid?>? _opened;
    private Result? _closed;

    public ScheduleFireRecordingSteps()
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(FireItemId);
        _tracker
            .Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IExecutionItem>.Succeeded(item.Object));
        _tracker
            .Setup(t => t.TransitionState(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        _tracker
            .Setup(t => t.Close(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Succeeded(1));
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    [Given("a fire of a schedule that states no tenant")]
    public void AFireOfAScheduleWithNoTenant() => _fire = Fire(null);

    [Given("a fire of a schedule of the tenant {string}")]
    public void AFireOfAScheduleOfTheTenant(string tenant) => _fire = Fire(Guid.Parse(tenant));

    [When("the fire is opened and then closed as {string}")]
    public Task TheFireIsOpenedAndClosed(string outcome) => OpenAndClose(Outcomes[outcome], null);

    [When("the fire is opened and then closed as {string} for the code {string} and the text {string}")]
    public Task TheFireIsOpenedAndClosedFor(string outcome, string code, string text)
        => OpenAndClose(Outcomes[outcome], Failure.From(new ClientMessage(MessageSeverity.Error, text, code, null, text)));

    // A client's relayed refusal: its own code on its message, the downstream's code in its details, as ApiClientBase builds one.
    [When("the fire is opened and then closed as {string} for the code {string} relaying the code {string} and the text {string}")]
    public Task TheFireIsOpenedAndClosedRelaying(string outcome, string code, string relayed, string text)
    {
        // Result is a union, so the refusal is a real Failure, built as ApiClientBase builds one.
        return OpenAndClose(
            Outcomes[outcome],
            Failure.From([new GenericMessage(MessageSeverity.Error, text, code)]).WithDetails(ResultDetails.Create(ResultDetailKeys.UpstreamCode, relayed)));
    }

    [When("the fire is opened and then closed in a state that is not one of the process states")]
    public Task TheFireIsClosedInNoProcessState() => OpenAndClose(ProcessStates.NotFound, null);

    [Then("the close was refused")]
    public void TheCloseWasRefused() => Assert.True(_closed is { IsFailure: true });

    // The line the recorder refuses the outcome with, built again for the same fire and item, so its code and text are the ones the item must hold.
    [Then("the item of the fire was closed {string} with the code and text of the line that refused its outcome")]
    public void TheItemWasClosedWithTheRefusal(string state)
    {
        var refusal = ScheduleFireLog<ScheduleFireRecordingSteps>.FireOutcomeUnknown(NullLogger<ScheduleFireRecordingSteps>.Instance, _fire!.ScheduleName, FireItemId);

        // FireOutcomeUnknown is a declared MessageLogging line (94305), so its message carries a code; a line without one fails here, never as a
        // close the tracker was not asked for.
        var code = refusal.Code;
        Assert.NotNull(code);
        TheItemWasClosedWith(state, code, refusal.Message);
    }

    [Then("the fire was opened with no item")]
    public void TheFireWasOpenedWithNoItem()
    {
        // A fire opened with no item answers a None, which is not IsSuccess on 2.0.
        Assert.True(_opened is { IsNone: true }, _opened?.CurrentMessage);
    }

    [Then("the tracker was asked for no item")]
    public void TheTrackerWasAskedForNoItem()
    {
        _tracker.Verify(t => t.CreateItem(
            It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Never);
        _tracker.Verify(t => t.Close(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Then("the item of the fire was closed {string} with the code {string} and the text {string}")]
    public void TheItemWasClosedWith(string state, string code, string text)
        => _tracker.Verify(t => t.Close(
            FireItemId, It.Is<IExecutionStateType>(s => string.Equals(s.Name, state, StringComparison.Ordinal)), code, text, It.IsAny<CancellationToken>()), Times.Once);

    [Then("the history row of the fire was written")]
    public void TheHistoryRowWasWritten()
        => _gateway.Verify(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Once);

    [Then("the recorder logged the line {int}")]
    public void TheRecorderLoggedTheLine(int eventId)
        => _logger.Verify(l => l.Log(
            It.IsAny<LogLevel>(), It.Is<EventId>(e => e.Id == eventId), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.AtLeastOnce);

    [Then("the recorder logged no line at the level {word}")]
    public void TheRecorderLoggedNoLineAt(string level)
        => _logger.Verify(l => l.Log(
            Enum.Parse<LogLevel>(level), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);

    private async Task OpenAndClose(IProcessState outcome, Result? reason)
    {
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(p => p.ByName(It.IsAny<string>())).Returns(_gateway.Object);
        var recorder = new ScheduleFireRecorder(_tracker.Object, gateways.Object, TimeProvider.System, _logger.Object);
        _opened = await recorder.Opened(_fire!, TestContext.Current.CancellationToken);
        _closed = await recorder.Closed(_fire!, _opened is { } opened && opened.HasSucceeded(out var openedValue) ? openedValue : null, outcome, reason, TestContext.Current.CancellationToken);
    }

    private static ScheduleFire Fire(Guid? tenant)
        => new(
            Guid.Parse("92420000-0000-0000-0000-0000000000a1"), "Nightly", tenant, "Nightly", "Cron", 0,
            new DateTime(2026, 12, 7, 2, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 7, 2, 0, 1, DateTimeKind.Utc),
            "Main", "sched", "Schedule", "scheduler-a", null);
}
