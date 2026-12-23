using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Data;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Scheduling.Tests.Scenarios;

/// <summary>
/// The steps of ScheduleRunRecords.feature (FDW-4598, FDW-6144, FDW-9494): the real recorder over a gateway whose answer to the update a scenario states, and a reporter
/// that remembers the fire it was given.
/// </summary>
[Binding]
internal sealed class ScheduleRunRecordSteps
{
    private static readonly Guid ScheduleId = Guid.Parse("01a1be2a-1344-7419-866c-a8bd65bf4a7b");
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Due = new(2026, 11, 9, 2, 40, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ran = Due.AddSeconds(3);

    private readonly Mock<IConfigurationGateway> _gateway = new();
    private readonly Mock<IScheduleFailureReporter> _reporter = new();
    private IGenericResult<int>? _answer;
    private IGenericResult _reported = GenericResult.Success();
    private IDataCommand? _command;
    private DataStoreTarget? _target;
    private ScheduleFireReport? _fire;
    private IGenericResult? _result;

    [Given("the schedule row takes the update")]
    public void TheRowTakesTheUpdate() => _answer = GenericResult<int>.Success(1);

    [Given("the schedule row answers the update with {int} rows")]
    public void TheRowAnswersWith(int rows) => _answer = GenericResult<int>.Success(rows);

    [Given("the schedule store refuses the update")]
    public void TheStoreRefuses() => _answer = GenericResult<int>.Failure(new GenericMessage("the store refused it"));

    [Given("the evaluations of the fire cannot be read")]
    public void TheEvaluationsCannotBeRead() => _reported = GenericResult.Failure(new GenericMessage("the evaluations could not be read"));

    [When("a fire that started a run is recorded for a schedule with {int} failed fires so far")]
    public Task AStartedFireIsRecorded(int failedSoFar) => Record(failedSoFar, false);

    [When("a fire that failed is recorded for a schedule with {int} failed fires so far")]
    public Task AFailedFireIsRecorded(int failedSoFar) => Record(failedSoFar, true);

    [Then("the recording succeeds")]
    public void TheRecordingSucceeds() => Assert.True(Assert.IsAssignableFrom<IGenericResult>(_result).IsSuccess, _result?.CurrentMessage);

    [Then("the recording fails")]
    public void TheRecordingFails() => Assert.True(Assert.IsAssignableFrom<IGenericResult>(_result).IsFailure);

    [Then("the recording is refused with the code {string}")]
    public void TheRecordingIsRefused(string code)
    {
        var result = Assert.IsAssignableFrom<IGenericResult>(_result);
        Assert.True(result.IsFailure);
        Assert.Equal(code, result.Messages[^1].Code);
    }

    [Then("the update was sent to {string} {string} {string}")]
    public void TheUpdateWasSentTo(string store, string path, string container)
    {
        Assert.NotNull(_command);
        Assert.Equal(new DataStoreTarget(store, path, container), _target);
    }

    [Then("the cached reads of {string} {string} {string} were invalidated")]
    public void TheCachedReadsWereInvalidated(string store, string path, string container) =>
        _gateway.Verify(g => g.InvalidateCachedResults(new DataStoreTarget(store, path, container)), Times.Once);

    [Then("no cached read was invalidated")]
    public void NoCachedReadWasInvalidated() => _gateway.Verify(g => g.InvalidateCachedResults(It.IsAny<DataStoreTarget>()), Times.Never);

    [Then("the count written is {int}")]
    public void TheCountWrittenIs(int count)
    {
        var update = Assert.IsType<UpdateCommand<ScheduleUpdateRecord>>(_command);
        Assert.True(update.SeeksRows);
        Assert.Equal(count, update.Data.ConsecutiveFailures);
    }

    [Then("the fire reported is the schedule's with {int} failed fires in a row, not started, due and run when it was")]
    public void TheFailedFireReported(int failures) => Assert.Equal(new ScheduleFireReport(ScheduleId, "Nightly", Tenant, Due, Ran, false, failures), _fire);

    [Then("the fire reported is the schedule's with {int} failed fires in a row, started, due and run when it was")]
    public void TheStartedFireReported(int failures) => Assert.Equal(new ScheduleFireReport(ScheduleId, "Nightly", Tenant, Due, Ran, true, failures), _fire);

    [Then("no fire was reported")]
    public void NoFireWasReported() => _reporter.Verify(r => r.Report(It.IsAny<ScheduleFireReport>(), It.IsAny<CancellationToken>()), Times.Never);

    private async Task Record(int failedSoFar, bool failed)
    {
        _reporter.Setup(r => r.Report(It.IsAny<ScheduleFireReport>(), It.IsAny<CancellationToken>()))
            .Callback((ScheduleFireReport fire, CancellationToken _) => _fire = fire)
            .ReturnsAsync(_reported);
        _gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget target, CancellationToken _) =>
            {
                _command = command;
                _target = target;
            })
            .ReturnsAsync(Assert.IsAssignableFrom<IGenericResult<int>>(_answer));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(_gateway.Object));
        var recorder = new ScheduleImplementationConfigurationProvider(
            NullLogger<ScheduleImplementationConfigurationProvider>.Instance, gateways.Object, "ConfigurationDb", "sched", "ScheduleConfiguration", _reporter.Object,
            TimeProvider.System);
        _result = await recorder.RecordRun(
            new ScheduleImplementationConfiguration { Id = ScheduleId, Name = "Nightly", TenantId = Tenant, ConsecutiveFailures = failedSoFar },
            Due, Ran, failed ? null : Ran.AddMinutes(5), failed ? "Failed" : "Pending", failed, TestContext.Current.CancellationToken).ConfigureAwait(false);
    }
}
