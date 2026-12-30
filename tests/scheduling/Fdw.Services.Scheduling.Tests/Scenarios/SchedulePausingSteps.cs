using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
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
/// The steps of SchedulePausing.feature (FDW-6144, FDW-9493): <see cref="ScheduleImplementationConfigurationProvider"/> as the schedule pauser, over a gateway that keeps the
/// command it was sent and answers the rows it is told to.
/// </summary>
[Binding]
internal sealed class SchedulePausingSteps
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ScheduleId = Guid.Parse("01a1be2a-1344-7419-866c-a8bd65bf4a7b");
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private const string Reason = "Rule 1 of evaluation 'ScheduleFailureLimit' matched on Schedule 'Nightly': consecutiveFailures = 3";

    private readonly Mock<IConfigurationGateway> _gateway = new();
    private IDataCommand? _sent;
    private int _rows;
    private string? _refusal;
    private Result? _paused;
    private ScheduleImplementationConfiguration? _schedule;

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private Result Paused() => Assert.IsAssignableFrom<Result>(_paused);

    private ScheduleImplementationConfiguration Schedule() => Assert.IsType<ScheduleImplementationConfiguration>(_schedule);

    [Given("the schedule's current row takes the write {int} time")]
    public void TheRowTakesTheWrite(int rows) => _rows = rows;

    [Given("the store refuses the write because {string}")]
    public void TheStoreRefusesTheWrite(string reason) => _refusal = reason;

    [When("a rule pauses the {string} the firing is about")]
    public async Task ARulePauses(string kind)
    {
        _gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => _sent = command)
            .ReturnsAsync(() => _refusal is { } reason ? Failure.From(new GenericMessage(MessageSeverity.Error, reason, "FDW-90021")) : Result<int>.Succeeded(_rows));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(_gateway.Object));
        _paused = await new ScheduleImplementationConfigurationProvider(
                NullLogger<ScheduleImplementationConfigurationProvider>.Instance, gateways.Object, "ConfigurationDb", "sched", "ScheduleConfiguration",
                Mock.Of<IScheduleFailureReporter>(), new FixedClock(Now))
            .Pause(
                new PolicyFiring<IEvaluationSubject>(
                    new ScheduleFireAttempt(
                        EvaluationSubjectKinds.ByName(kind), ScheduleId, "Nightly", Tenant, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, false, 3L), "ScheduleFailureLimit", 1,
                    new Dictionary<string, object?>(StringComparer.Ordinal) { ["consecutiveFailures"] = 3L }, Reason),
                TestContext.Current.CancellationToken);
    }

    [Then("the pause succeeds")]
    public void ThePauseSucceeds() => Assert.True(Paused().IsSuccess, Paused().CurrentMessage);

    [Then("the schedule's row is disabled, paused now, with the firing's reason")]
    public void TheRowIsDisabled()
    {
        var update = Assert.IsType<UpdateCommand<SchedulePauseRecord>>(_sent);
        Assert.True(update.SeeksRows);
        var write = update.Data;
        Assert.Equal((false, Now, Reason), (write.IsEnabled, write.PausedAt, write.PausedReason));
    }

    [Then("the cached reads of the schedules are cleared")]
    public void TheCachedReadsAreCleared() =>
        _gateway.Verify(g => g.InvalidateCachedResults(new DataStoreTarget("ConfigurationDb", "sched", "ScheduleConfiguration")), Times.Once);

    [Then("the pause is refused with the code {string}")]
    public void ThePauseIsRefused(string code)
    {
        Assert.True(Paused().IsFailure);
        Assert.Equal(code, Assert.IsType<FailureMessage>(Paused().FirstFailureMessage()).Code);
    }

    [Then("the pause is refused because {string}, then with the code {string}")]
    public void ThePauseIsRefusedBecause(string reason, string code)
    {
        Assert.True(Paused().IsFailure);
        Assert.Equal(reason, Paused().Messages[0].Message);
        Assert.Equal(code, Paused().Messages[^1].Code);
    }

    [Then("nothing is written")]
    public void NothingIsWritten() => Assert.Null(_sent);

    [Given("a schedule paused after {int} failed fires")]
    public void APausedSchedule(int failures) =>
        _schedule = new ScheduleImplementationConfiguration { IsEnabled = false, ConsecutiveFailures = failures, PausedAt = Now, PausedReason = "paused by a rule" };

    [When("the schedule is enabled")]
    public void TheScheduleIsEnabled() => Schedule().ChangeEnabled(true);

    [When("the schedule is disabled")]
    public void TheScheduleIsDisabled() => Schedule().ChangeEnabled(false);

    [When("it has failed {int} fires in a row and is enabled again")]
    public void ItHasFailedAndIsEnabledAgain(int failures)
    {
        Schedule().ConsecutiveFailures = failures;
        Schedule().ChangeEnabled(true);
    }

    [Then("it is enabled, with no failed fires, no pause time and no pause reason")]
    public void ItIsEnabledAfresh()
    {
        Assert.Equal((true, 0), (Schedule().IsEnabled, Schedule().ConsecutiveFailures));
        Assert.Null(Schedule().PausedAt);
        Assert.Null(Schedule().PausedReason);
    }

    [Then("it is enabled, with {int} failed fires")]
    public void ItIsEnabledWith(int failures) => Assert.Equal((true, failures), (Schedule().IsEnabled, Schedule().ConsecutiveFailures));

    [Then("it is disabled, with {int} failed fires")]
    public void ItIsDisabledWith(int failures) => Assert.Equal((false, failures), (Schedule().IsEnabled, Schedule().ConsecutiveFailures));
}
