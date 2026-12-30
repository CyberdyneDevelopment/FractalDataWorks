using System;
using System.Globalization;
using System.Linq;
using Fdw.Services.Scheduling.Abstractions.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Abstractions.Tests.Models;

/// <summary>
/// Tests for <see cref="CronTimetable"/> (FDW-11155): five fields, a stated time zone, and the times it gives.
/// </summary>
public class CronTimetableTests
{
    private static DateTimeOffset At(string utc) => DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture);

    private static CronTimetable Timetable(string expression, string zone)
    {
        var result = CronTimetable.Parse(expression, zone, NullLogger.Instance);
        result.HasSucceeded(out var timetable).ShouldBeTrue();
        return timetable!;
    }

    [Theory]
    [InlineData("99 99 * * *", "SCHEDULING-21014")]
    [InlineData("0 9 * * NOPE", "SCHEDULING-21014")]
    [InlineData("0 0 9 * * MON-FRI", "SCHEDULING-21015")]
    [InlineData("0 9 * *", "SCHEDULING-21015")]
    [InlineData("@daily", "SCHEDULING-21015")]
    [InlineData("0 9 ? * MON", "SCHEDULING-21015")]
    [InlineData("0 9 1 * MON", "SCHEDULING-21015")]
    [InlineData("0 0 30 2 *", "SCHEDULING-21018")]
    [InlineData("", "SCHEDULING-20000")]
    [InlineData(null, "SCHEDULING-20000")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AWrongExpressionIsRefusedWithItsCode(string? expression, string code)
    {
        var result = CronTimetable.Parse(expression, "UTC", NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Messages[0].Code.ShouldBe(code);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void AnExpressionWithNoTimeZoneIsRefused()
    {
        CronTimetable.Parse("0 9 * * *", null, NullLogger.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void TheNextTimeIsStrictlyAfterTheMoment()
    {
        var timetable = Timetable("0 9 * * MON-FRI", "UTC");

        // 2027-01-01 is a Friday.
        timetable.NextAfter(At("2027-01-01T09:00:00Z")).ShouldBe(At("2027-01-04T09:00:00Z"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void TheTimesOfARangeLeaveOutItsStartAndKeepItsEnd()
    {
        var timetable = Timetable("0 * * * *", "UTC");

        timetable.Times(At("2027-01-01T00:00:00Z"), At("2027-01-01T03:00:00Z"), TestContext.Current.CancellationToken)
            .ToList()
            .ShouldBe([At("2027-01-01T01:00:00Z"), At("2027-01-01T02:00:00Z"), At("2027-01-01T03:00:00Z")]);
    }

    // America/Chicago in 2027: the clocks go forward on 14 March and back on 7 November.
    [Theory]
    [InlineData("30 2 * * *", "2027-03-14T00:00:00Z", "2027-03-14T08:00:00Z", "2027-03-15T07:30:00Z")]
    [InlineData("30 1 * * *", "2027-11-07T00:00:00Z", "2027-11-07T06:30:00Z", "2027-11-08T07:30:00Z")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public void ADayOnWhichTheClocksChangeHasOneTime(string expression, string after, string first, string second)
    {
        var timetable = Timetable(expression, "America/Chicago");

        var firstTime = timetable.NextAfter(At(after));

        firstTime.ShouldBe(At(first));
        timetable.NextAfter(firstTime!.Value).ShouldBe(At(second));
    }
}
