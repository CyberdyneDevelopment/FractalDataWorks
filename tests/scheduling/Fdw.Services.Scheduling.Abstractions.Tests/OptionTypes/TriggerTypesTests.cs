using Fdw.Services.Scheduling.Abstractions.OptionTypes;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Abstractions.Tests.OptionTypes;

public class TriggerTypesTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void CronPropertyReturnsInstance()
    {
        var result = TriggerTypes.Cron;

        result.ShouldNotBeNull();
        result.Name.ShouldBe("Cron");
        result.RequiresSchedule.ShouldBeTrue();
        result.IsImmediate.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void IntervalPropertyReturnsInstance()
    {
        var result = TriggerTypes.Interval;

        result.ShouldNotBeNull();
        result.Name.ShouldBe("Interval");
        result.RequiresSchedule.ShouldBeTrue();
        result.IsImmediate.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void ManualPropertyReturnsInstance()
    {
        var result = TriggerTypes.Manual;

        result.ShouldNotBeNull();
        result.Name.ShouldBe("Manual");
        result.RequiresSchedule.ShouldBeFalse();
        result.IsImmediate.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void OncePropertyReturnsInstance()
    {
        var result = TriggerTypes.Once;

        result.ShouldNotBeNull();
        result.Name.ShouldBe("Once");
        result.RequiresSchedule.ShouldBeFalse(); // Once triggers do not require schedule persistence
        result.IsImmediate.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void EventPropertyReturnsInstance()
    {
        var result = TriggerTypes.Event;

        result.ShouldNotBeNull();
        result.Name.ShouldBe("Event");
        result.RequiresSchedule.ShouldBeFalse();
        result.IsImmediate.ShouldBeTrue();
    }
}
