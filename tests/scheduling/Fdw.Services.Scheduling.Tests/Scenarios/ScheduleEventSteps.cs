using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Clients.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Tests.Scenarios;

/// <summary>The steps of ScheduleEvents.feature (FDW-8220): the schedules waiting for an event and the engine that fires them.</summary>
[Binding]
internal sealed class ScheduleEventSteps
{
    private readonly List<IScheduleImplementationConfiguration> _schedules = [];
    private readonly Mock<IFrameworkSchedulingService> _engine = new();
    private ScheduleEventAnswer? _answer;

    public ScheduleEventSteps() =>
        _engine.Setup(e => e.TriggerSchedule(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

    [Given("these schedules:")]
    public void TheseSchedules(Table table)
    {
        foreach (var row in table.Rows)
        {
            var schedule = new Mock<IScheduleImplementationConfiguration>();
            schedule.SetupGet(s => s.Id).Returns(Guid.NewGuid());
            schedule.SetupGet(s => s.Name).Returns(row["name"]);
            schedule.SetupGet(s => s.ScheduleType).Returns(row["kind"]);
            schedule.SetupGet(s => s.IsEnabled).Returns(string.Equals(row["enabled"], "yes", StringComparison.Ordinal));
            schedule.SetupGet(s => s.EventName).Returns(string.Equals(row["event"], "no value", StringComparison.Ordinal) ? null : row["event"]);
            _schedules.Add(schedule.Object);
        }
    }

    [Given("the engine refuses {string} with the code {string}")]
    public void TheEngineRefuses(string name, string code)
    {
        var reason = new Mock<IGenericMessage>();
        reason.SetupGet(m => m.Code).Returns(code);
        reason.SetupGet(m => m.Message).Returns($"{name} cannot be fired");
        // Work the key out before the Setup: a method call left inside the Setup argument is not matched against the call, so the refusal was ignored and every schedule fired (FDW-10876).
        var key = ScheduleKeys.Of(_schedules.Single(s => string.Equals(s.Name, name, StringComparison.Ordinal)));
        _engine.Setup(e => e.TriggerSchedule(key, It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(reason.Object));
    }

    [When("the event {string} is raised")]
    public async Task TheEventIsRaised(string eventName)
    {
        var raised = await ScheduleEventRaise.Fire(
            eventName, ScheduleEventRaise.Waiting(_schedules, eventName), _engine.Object, TestContext.Current.CancellationToken);

        raised.HasSucceeded(out var raisedValue).ShouldBeTrue();
        _answer = raisedValue.ShouldNotBeNull();
    }

    [Then("the schedules fired are {string}")]
    public void TheSchedulesFiredAre(string names) =>
        Answer.Fired.ShouldBe(names.Split(',', StringSplitOptions.TrimEntries), ignoreOrder: false);

    [Then("the engine was asked for each of the {int} schedules by its Id")]
    public void TheEngineWasAskedById(int count)
    {
        _schedules.Count.ShouldBe(count);
        foreach (var schedule in _schedules)
            _engine.Verify(e => e.TriggerSchedule(schedule.Id.ToString("D"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Then("no schedule is fired")]
    public void NoScheduleIsFired()
    {
        Answer.Fired.ShouldBeEmpty();
        _engine.Verify(e => e.TriggerSchedule(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Then("no schedule is reported as not fired")]
    public void NoScheduleIsReportedAsNotFired() => Answer.NotFired.ShouldBeEmpty();

    [Then("the answer is for the event {string}")]
    public void TheAnswerIsForTheEvent(string eventName) => Answer.EventName.ShouldBe(eventName);

    [Then("{string} is reported as not fired with the code {string}")]
    public void IsReportedAsNotFired(string name, string code)
    {
        var notFired = Answer.NotFired.ShouldHaveSingleItem();

        notFired.Name.ShouldBe(name);
        notFired.Code.ShouldBe(code);
    }

    private ScheduleEventAnswer Answer => _answer.ShouldNotBeNull();
}
