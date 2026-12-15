using System.Globalization;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Endpoints;
using Reqnroll;

namespace Fdw.Web.Api.Tests.Endpoints.Scheduling;

/// <summary>The steps of ScheduleEventAndOnceReads.feature (FDW-8584): the two reads of a schedule are the mapper's Detail and Summary.</summary>
[Binding]
internal sealed class ScheduleEventAndOnceSteps
{
    private ScheduleImplementationConfiguration? _stored;
    private ScheduleDetailDto? _alone;
    private ScheduleSummaryDto? _row;

    [Given("a stored {string} schedule {string} that waits for the event {string}")]
    public void AStoredEventSchedule(string kind, string name, string eventName)
    {
        _stored = Stored(kind, name);
        _stored.EventName = eventName;
    }

    [Given("a stored {string} schedule {string} that fires once at {string}")]
    public void AStoredOnceSchedule(string kind, string name, string at)
    {
        _stored = Stored(kind, name);
        _stored.OneTimeDateTime = DateTimeOffset.Parse(at, CultureInfo.InvariantCulture);
    }

    [Given("a stored {string} schedule {string} with the cron expression {string}")]
    public void AStoredCronSchedule(string kind, string name, string cron)
    {
        _stored = Stored(kind, name);
        _stored.CronExpression = cron;
    }

    [When("the schedule is read alone and as a row of the list")]
    public void TheScheduleIsRead()
    {
        var stored = _stored.ShouldNotBeNull();
        _alone = ScheduleDtoMapper.Detail(stored);
        _row = ScheduleDtoMapper.Summary(stored);
    }

    [Then("both reads state the event {string}")]
    public void BothStateTheEvent(string eventName)
    {
        _alone.ShouldNotBeNull().EventName.ShouldBe(eventName);
        _row.ShouldNotBeNull().EventName.ShouldBe(eventName);
    }

    [Then("both reads state no event")]
    public void BothStateNoEvent()
    {
        _alone.ShouldNotBeNull().EventName.ShouldBeNull();
        _row.ShouldNotBeNull().EventName.ShouldBeNull();
    }

    [Then("both reads state the one-time date {string}")]
    public void BothStateTheDate(string at)
    {
        var expected = DateTimeOffset.Parse(at, CultureInfo.InvariantCulture);
        _alone.ShouldNotBeNull().OneTimeDateTime.ShouldBe(expected);
        _row.ShouldNotBeNull().OneTimeDateTime.ShouldBe(expected);
    }

    [Then("both reads state no one-time date")]
    public void BothStateNoDate()
    {
        _alone.ShouldNotBeNull().OneTimeDateTime.ShouldBeNull();
        _row.ShouldNotBeNull().OneTimeDateTime.ShouldBeNull();
    }

    private static ScheduleImplementationConfiguration Stored(string kind, string name) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        PipelineId = Guid.NewGuid(),
        PipelineName = "Usgs",
        Implementation = kind,
    };
}
