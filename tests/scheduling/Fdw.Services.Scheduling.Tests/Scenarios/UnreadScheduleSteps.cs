using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Tests.Scenarios;

/// <summary>The steps of UnreadSchedules.feature (FDW-8360).</summary>
[Binding]
internal sealed class UnreadScheduleSteps
{
    private const int LeftOutEventId = 11022;

    private readonly UnreadScheduleState _state;

    public UnreadScheduleSteps(UnreadScheduleState state) => _state = state;

    [Given("a scheduler pass that reads the schedules without {string} with the code {string}")]
    public void APassWithout(string name, string code) => _state.Answer = ReadWithout(name, code);

    [Given("a scheduler pass that reads every schedule")]
    public void APassThatReadsEvery() => _state.Answer = Result.Succeeded();

    [Given("the schedule list was read without {string} with the code {string}")]
    public void TheListWasReadWithout(string name, string code) => _state.Answer = ReadWithout(name, code);

    [When("the loop runs {int} passes")]
    public async Task TheLoopRuns(int passes)
    {
        var role = new Mock<ISlotRole>();
        role.Setup(r => r.BackgroundWorkMayRun()).Returns(Result<bool>.Succeeded(true));
        var loop = new UnreadScheduleLoop(role.Object, _state.Log.ForOwner<UnreadScheduleLoop>(), _state.Answer, passes);

        await loop.StartAsync(TestContext.Current.CancellationToken);
        await loop.Done.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await loop.StopAsync(TestContext.Current.CancellationToken);
    }

    [When("the schedules the read left out are stated for an event")]
    public void TheLeftOutAreStated() => _state.NotFired = ScheduleEventRaise.Unread(_state.Answer.Messages);

    [Then("{int} warnings state that {string} does not fire, with the code {string}")]
    public void WarningsState(int count, string name, string code)
    {
        var warnings = _state.Log.Entries.Where(entry => entry.EventId.Id == LeftOutEventId).ToList();
        warnings.Count.ShouldBe(count);
        warnings.ShouldAllBe(entry => entry.Level == LogLevel.Warning
            && entry.Text.Contains(name, StringComparison.Ordinal)
            && entry.Text.Contains(code, StringComparison.Ordinal));
    }

    [Then("no warning states a schedule left out")]
    public void NoWarning() => _state.Log.Entries.ShouldNotContain(entry => entry.EventId.Id == LeftOutEventId);

    [Then("{string} is stated as not fired by the event with the code {string}")]
    public void IsStatedAsNotFired(string name, string code)
    {
        var notFired = _state.NotFired.ShouldHaveSingleItem();
        notFired.Name.ShouldBe(name);
        notFired.Code.ShouldBe(code);
    }

    private static Result ReadWithout(string name, string code) => Result.Succeeded(new LeftOutListMemberMessage(new LeftOutListMember
    {
        Name = name,
        Implementation = "Gone",
        Code = code,
        Message = $"No implementation is attached under 'Gone' for '{name}'",
    }));
}
