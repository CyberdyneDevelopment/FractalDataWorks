using System;
using System.Collections.Generic;
using Fdw.Services.Scheduling.Abstractions.Models;
using Fdw.Services.Scheduling.Abstractions.OptionTypes;
using Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;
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

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void EventValidateTriggerSucceedsWithEventName()
    {
        var trigger = Trigger.CreateEvent("Post-extract", eventName: "ExtractCompleted");

        TriggerTypes.Event.ValidateTrigger(trigger).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void EventValidateTriggerFailsWhenEventNameMissing()
    {
        TriggerTypes.Event.ValidateTrigger(Trigger.CreateManual("NoEventName")).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void EventGetNextRunTimeFails()
    {
        var trigger = Trigger.CreateEvent("Post-extract", eventName: "ExtractCompleted");

        TriggerTypes.Event.GetNextRunTime(trigger, lastExecution: null).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public void CreateEventPopulatesTypeAndConfiguration()
    {
        var trigger = Trigger.CreateEvent("Post-extract", eventName: "ExtractCompleted", description: "After extract");

        trigger.TriggerType.ShouldBe("Event");
        trigger.TriggerName.ShouldBe("Post-extract");
        trigger.Configuration["EventName"].ShouldBe("ExtractCompleted");
        trigger.Configuration["Description"].ShouldBe("After extract");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void CreateEventRejectsBlankEventName()
    {
        Should.Throw<ArgumentException>(() => Trigger.CreateEvent("Post-extract", eventName: "   "));
    }

    // FDW-8150: nothing assumes UTC. A trigger that is computed in a time zone states it; one that does not is refused with a coded message
    // that says which key is missing.
    private const string TimeZoneRequiredCode = "SCHEDULING-21036";
    private const string CronEveryMorning = "0 9 * * *";

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void ACronTriggerThatStatesNoTimeZoneIsRefusedWhenItsNextRunIsAsked()
    {
        var next = TriggerTypes.Cron.GetNextRunTime(Trigger.CreateCron("Morning", CronEveryMorning), lastExecution: null);

        next.IsFailure.ShouldBeTrue();
        next.Messages[^1].Code.ShouldBe(TimeZoneRequiredCode);
        next.CurrentMessage.ShouldNotBeNull().ShouldContain("TimeZoneId");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void ACronTriggerThatStatesNoTimeZoneIsRefusedWhenItIsValidated()
    {
        var validated = TriggerTypes.Cron.ValidateTrigger(Trigger.CreateCron("Morning", CronEveryMorning));

        validated.IsFailure.ShouldBeTrue();
        validated.Messages[^1].Code.ShouldBe(TimeZoneRequiredCode);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void ACronTriggerThatStatesAnUnknownTimeZoneIsRefusedAndNotComputedInUtc()
    {
        var trigger = Trigger.CreateCron("Morning", CronEveryMorning, "Not/AZone");

        TriggerTypes.Cron.GetNextRunTime(trigger, lastExecution: null).IsFailure.ShouldBeTrue();
        TriggerTypes.Cron.ValidateTrigger(trigger).IsFailure.ShouldBeTrue();
    }

    // FDW-9092: the refusal of an unknown zone states the zone the trigger was configured with, never only the exception's text.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void ACronTriggerThatStatesAnUnknownTimeZoneNamesThatZoneInItsRefusal()
    {
        var trigger = Trigger.CreateCron("Morning", CronEveryMorning, "Not/AZone");

        var next = TriggerTypes.Cron.GetNextRunTime(trigger, lastExecution: null);

        next.IsFailure.ShouldBeTrue();
        next.Messages[^1].Code.ShouldBe("SCHEDULING-21034");
        next.CurrentMessage.ShouldNotBeNull().ShouldContain("'Not/AZone'");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void ACronTriggerThatStatesATimeZoneHasANextRun()
    {
        var trigger = Trigger.CreateCron("Morning", CronEveryMorning, "UTC");

        TriggerTypes.Cron.ValidateTrigger(trigger).IsSuccess.ShouldBeTrue();
        TriggerTypes.Cron.GetNextRunTime(trigger, lastExecution: null).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AOnceTriggerWhoseStartTimeIsNotInUtcNeedsATimeZone()
    {
        // Trigger.CreateOnce takes only a UTC time, so the trigger is built as a stored one reads: a start time that is not UTC, and no time zone.
        var stored = new Mock<IGenericTrigger>();
        stored.SetupGet(trigger => trigger.TriggerName).Returns("Later");
        stored.SetupGet(trigger => trigger.TriggerType).Returns("Once");
        stored.SetupGet(trigger => trigger.Configuration).Returns(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [Once.StartTimeKey] = DateTime.SpecifyKind(DateTime.UtcNow.AddHours(2), DateTimeKind.Unspecified),
        });

        var next = TriggerTypes.Once.GetNextRunTime(stored.Object, lastExecution: null);

        next.IsFailure.ShouldBeTrue();
        next.Messages[^1].Code.ShouldBe(TimeZoneRequiredCode);
    }

    // FDW-9092: a local start time that does not exist in the stated zone (02:30 on the spring-forward day of New York) cannot be read, and the failure names the
    // configuration key that holds the start time, not the exception's text.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AOnceTriggerWhoseStartTimeFallsInTheSpringGapOfItsZoneNamesTheStartTimeKey()
    {
        var stored = new Mock<IGenericTrigger>();
        stored.SetupGet(trigger => trigger.TriggerName).Returns("Gap");
        stored.SetupGet(trigger => trigger.TriggerType).Returns("Once");
        stored.SetupGet(trigger => trigger.Configuration).Returns(new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [Once.StartTimeKey] = new DateTime(2026, 3, 8, 2, 30, 0, DateTimeKind.Unspecified),
            [Once.TimeZoneIdKey] = "America/New_York",
        });

        var next = TriggerTypes.Once.GetNextRunTime(stored.Object, lastExecution: null);

        next.IsFailure.ShouldBeTrue();
        next.Messages[^1].Code.ShouldBe("SCHEDULING-21037");
        next.CurrentMessage.ShouldNotBeNull().ShouldContain($"'{Once.StartTimeKey}'");
    }

    // FDW-9098: a Once trigger that has run has no next run, and the refusal says that: it is not the message of a start time stated too far in the past.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AOnceTriggerThatHasAlreadyRunIsRefusedAsHavingRunNotAsAStartTimeTooFarInThePast()
    {
        var utc = DateTime.SpecifyKind(DateTime.UtcNow.AddHours(2), DateTimeKind.Utc);
        var ranAt = new DateTime(2026, 12, 3, 9, 30, 0, DateTimeKind.Utc);

        var next = TriggerTypes.Once.GetNextRunTime(Trigger.CreateOnce("Later", utc), lastExecution: ranAt);

        next.IsFailure.ShouldBeTrue();
        next.Messages[^1].Code.ShouldBe("SCHEDULING-41002");
        next.Messages[^1].Code.ShouldNotBe("SCHEDULING-21021");
        next.CurrentMessage.ShouldNotBeNull().ShouldContain("2026-12-03 09:30:00");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AOnceTriggerWhoseStartTimeIsInUtcNeedsNoTimeZone()
    {
        var utc = DateTime.SpecifyKind(DateTime.UtcNow.AddHours(2), DateTimeKind.Utc);

        var next = TriggerTypes.Once.GetNextRunTime(Trigger.CreateOnce("Later", utc), lastExecution: null);

        next.IsSuccess.ShouldBeTrue(next.CurrentMessage);
    }

    // FDW-9026: an interval is a length of time. The next run is the reference instant plus the minutes in UTC, and no zone is read, so the hour
    // a daylight-saving change skips or repeats cannot make a valid schedule refused.
    private static IGenericTrigger StoredInterval(int minutes, string? timeZoneId)
    {
        var configuration = new Dictionary<string, object>(StringComparer.Ordinal) { [Interval.IntervalMinutesKey] = minutes };
        if (timeZoneId is not null)
            configuration[Interval.TimeZoneIdKey] = timeZoneId;

        var stored = new Mock<IGenericTrigger>();
        stored.SetupGet(trigger => trigger.TriggerName).Returns("Hourly");
        stored.SetupGet(trigger => trigger.TriggerType).Returns("Interval");
        stored.SetupGet(trigger => trigger.Configuration).Returns(configuration);
        return stored.Object;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("UTC")]
    [InlineData("America/New_York")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AnHourlyIntervalAcrossTheSpringGapOfNewYorkIsExactlySixtyMinutes(string? timeZoneId)
    {
        // 2026-03-08 06:30 UTC is 01:30 EST; local time then skips 02:00-03:00, so 02:30 local does not exist.
        var last = new DateTime(2026, 3, 8, 6, 30, 0, DateTimeKind.Utc);

        var next = TriggerTypes.Interval.GetNextRunTime(StoredInterval(60, timeZoneId), last);

        next.IsSuccess.ShouldBeTrue(next.CurrentMessage);
        next.Value.ShouldBe(new DateTimeOffset(2026, 3, 8, 7, 30, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("UTC")]
    [InlineData("America/New_York")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AnHourlyIntervalAcrossTheAutumnOverlapOfNewYorkIsExactlySixtyMinutes(string? timeZoneId)
    {
        // 2026-11-01 05:30 UTC is 01:30 EDT; local time then repeats 01:00-02:00, so 02:30 local is the wrong hour.
        var last = new DateTime(2026, 11, 1, 5, 30, 0, DateTimeKind.Utc);

        var next = TriggerTypes.Interval.GetNextRunTime(StoredInterval(60, timeZoneId), last);

        next.IsSuccess.ShouldBeTrue(next.CurrentMessage);
        next.Value.ShouldBe(new DateTimeOffset(2026, 11, 1, 6, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AnIntervalThatStatesAZoneTheMachineDoesNotKnowStillHasTheSameNextRun()
    {
        var last = new DateTime(2026, 3, 8, 6, 30, 0, DateTimeKind.Utc);

        var next = TriggerTypes.Interval.GetNextRunTime(StoredInterval(60, "Not/AZone"), last);
        var validated = TriggerTypes.Interval.ValidateTrigger(StoredInterval(60, "Not/AZone"));

        next.IsSuccess.ShouldBeTrue(next.CurrentMessage);
        next.Value.ShouldBe(new DateTimeOffset(2026, 3, 8, 7, 30, 0, TimeSpan.Zero));
        validated.IsSuccess.ShouldBeTrue(validated.CurrentMessage);
    }

    // FDW-10370: an interval's start time without an offset is read in the trigger's own time zone, never in the zone of the host.
    private static IGenericTrigger IntervalFrom(object startTime, string? timeZoneId)
    {
        var configuration = new Dictionary<string, object>(StringComparer.Ordinal) { [Interval.IntervalMinutesKey] = 60, [Interval.StartTimeKey] = startTime };
        if (timeZoneId is not null)
            configuration[Interval.TimeZoneIdKey] = timeZoneId;

        var stored = new Mock<IGenericTrigger>();
        stored.SetupGet(trigger => trigger.TriggerName).Returns("From");
        stored.SetupGet(trigger => trigger.TriggerType).Returns("Interval");
        stored.SetupGet(trigger => trigger.Configuration).Returns(configuration);
        return stored.Object;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AnIntervalWhoseStartTimeHasNoOffsetRequiresATimeZone()
    {
        var trigger = IntervalFrom("2099-06-01T08:00:00", timeZoneId: null);

        TriggerTypes.Interval.ValidateTrigger(trigger).Messages[^1].Code.ShouldBe(TimeZoneRequiredCode);
        TriggerTypes.Interval.GetNextRunTime(trigger, lastExecution: null).Messages[^1].Code.ShouldBe(TimeZoneRequiredCode);
    }

    [Theory]
    [InlineData("2099-06-01T08:00:00", "America/New_York")]
    [InlineData("2099-06-01T08:00:00-04:00", null)]
    [InlineData("2099-06-01T12:00:00Z", null)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AnIntervalsStartTimeIsTheMomentItsOffsetOrItsTimeZoneGives(string startTime, string? timeZoneId)
    {
        var next = TriggerTypes.Interval.GetNextRunTime(IntervalFrom(startTime, timeZoneId), lastExecution: null);
        var same = TriggerTypes.Interval.GetNextRunTime(IntervalFrom(new DateTimeOffset(2099, 6, 1, 8, 0, 0, TimeSpan.FromHours(-4)), timeZoneId: null), lastExecution: null);

        next.IsSuccess.ShouldBeTrue(next.CurrentMessage);
        next.Value.ShouldBe(same.Value);
        next.Value.UtcDateTime.Date.ShouldBe(new DateTime(2099, 6, 1));
    }
}
