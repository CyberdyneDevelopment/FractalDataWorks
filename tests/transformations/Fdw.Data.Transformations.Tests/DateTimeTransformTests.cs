using System;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace Fdw.Data.Transformations.Tests;

/// <summary>The date/time family, including the two that read other fields.</summary>
public sealed class DateTimeTransformTests
{
    [Fact]
    public async Task ParseDateOnlyReadsAnIsoDate()
    {
        var result = await new ParseDateOnlyFieldTransformer().Transform(
            "2026-08-26", TransformTestContext.With(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(new DateOnly(2026, 8, 26));
    }

    [Fact]
    public async Task ParseDateOnlyHonoursTheConfiguredFormat()
    {
        var result = await new ParseDateOnlyFieldTransformer().Transform(
            "04/03/2026", TransformTestContext.With(("format", "dd/MM/yyyy")), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBe(new DateOnly(2026, 3, 4));
    }

    [Fact]
    public async Task FromUnixMillisecondsConvertsTheEpochOffset()
    {
        // 1,000,000,000,000 ms after the epoch is 2001-09-09T01:46:40Z.
        var result = await new FromUnixMillisecondsFieldTransformer().Transform(
            1_000_000_000_000L, TransformTestContext.With(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var actual = resultValue.ShouldBeOfType<DateTimeOffset>();
        actual.ToUniversalTime().ShouldBe(new DateTimeOffset(2001, 9, 9, 1, 46, 40, TimeSpan.Zero));
    }

    [Fact]
    public async Task ParseDateTimeOffsetReadsAnOffsetAndKeepsIt()
    {
        var result = await new ParseDateTimeOffsetFieldTransformer().Transform(
            "2026-08-26T10:00:00-05:00", TransformTestContext.With(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var actual = resultValue.ShouldBeOfType<DateTimeOffset>();
        actual.Offset.ShouldBe(TimeSpan.FromHours(-5));
        actual.ToUniversalTime().Hour.ShouldBe(15);
    }

    [Fact]
    public async Task AddDurationAddsTheConfiguredAmount()
    {
        // "Minutes" is a DurationUnitTypes option — the unit vocabulary is a collection, not free text.
        var result = await new AddDurationFieldTransformer().Transform(
            new DateTimeOffset(2026, 8, 26, 10, 0, 0, TimeSpan.Zero),
            TransformTestContext.With(("amount", "90"), ("unit", "Minutes")),
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var actual = resultValue.ShouldBeOfType<DateTimeOffset>();
        actual.ToUniversalTime().ShouldBe(new DateTimeOffset(2026, 8, 26, 11, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task AddDurationInTicksAddsExactlyOneHundredNanosecondsPerTick()
    {
        // FDW-1983: "the last successful run plus one tick" and "the run's start minus one tick" are written in the unit Ticks.
        var start = new DateTimeOffset(2026, 8, 26, 10, 0, 0, TimeSpan.Zero);

        var after = await new AddDurationFieldTransformer().Transform(
            start, TransformTestContext.With(("amount", "1"), ("unit", "Ticks")), TestContext.Current.CancellationToken);
        var before = await new AddDurationFieldTransformer().Transform(
            start, TransformTestContext.With(("amount", "-1"), ("unit", "Ticks")), TestContext.Current.CancellationToken);

        after.HasSucceeded(out var afterValue).ShouldBeTrue();
        afterValue.ShouldBeOfType<DateTimeOffset>().Ticks.ShouldBe(start.Ticks + 1);
        before.ShouldHaveSucceeded().ShouldBeOfType<DateTimeOffset>().Ticks.ShouldBe(start.Ticks - 1);
    }

    [Fact]
    public async Task AddDurationInMillisecondsAddsThousandthsOfASecond()
    {
        var result = await new AddDurationFieldTransformer().Transform(
            new DateTimeOffset(2026, 8, 26, 10, 0, 0, TimeSpan.Zero),
            TransformTestContext.With(("amount", "250"), ("unit", "Milliseconds")),
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeOfType<DateTimeOffset>().ToUniversalTime().ShouldBe(new DateTimeOffset(2026, 8, 26, 10, 0, 0, 250, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("1e30")]
    public void AnAmountOfTicksThatIsNotAWholeNumberThatFitsIsRefusedNotRounded(string amount)
    {
        var refused = Should.Throw<InvalidOperationException>(() =>
        {
            _ = new AddDurationFieldTransformer().Transform(
                new DateTimeOffset(2026, 8, 26, 10, 0, 0, TimeSpan.Zero),
                TransformTestContext.With(("amount", amount), ("unit", "Ticks")),
                TestContext.Current.CancellationToken);
        });

        refused.Message.ShouldContain("Ticks");
    }

    [Fact]
    public async Task TimezoneMovesTheInstantIntoTheNamedZone()
    {
        // Same instant, expressed in Eastern — August is daylight time, so UTC-4. The zone name is a
        // TimeZoneTypes option, not an IANA id: the collection is the vocabulary.
        var result = await new TimezoneFieldTransformer().Transform(
            new DateTimeOffset(2026, 8, 26, 16, 0, 0, TimeSpan.Zero),
            TransformTestContext.With(("zone", "Eastern")),
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var actual = resultValue.ShouldBeOfType<DateTimeOffset>();
        actual.ToUniversalTime().ShouldBe(new DateTimeOffset(2026, 8, 26, 16, 0, 0, TimeSpan.Zero));
        actual.Offset.ShouldBe(TimeSpan.FromHours(-4));
    }

    [Fact]
    public async Task AddDurationToFieldTakesAnotherFieldAndAddsTheDuration()
    {
        // The name now says it: reads the named field AND adds the duration. Subtraction is a
        // negative amount, so there is no second transformer for it.
        var result = await new AddDurationToFieldFieldTransformer().Transform(
            null,
            TransformTestContext.With(
                TransformTestContext.Row(("kickoff", new DateTimeOffset(2026, 8, 26, 17, 0, 0, TimeSpan.Zero))),
                ("sourceField", "kickoff"), ("amount", "3"), ("unit", "Hours")),
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var actual = resultValue.ShouldBeOfType<DateTimeOffset>();
        actual.ToUniversalTime().ShouldBe(new DateTimeOffset(2026, 8, 26, 20, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task AddDurationToFieldKeepsAValueThatIsAlreadyThere()
    {
        var present = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var result = await new AddDurationToFieldFieldTransformer().Transform(
            present,
            TransformTestContext.With(
                TransformTestContext.Row(("kickoff", new DateTimeOffset(2026, 8, 26, 17, 0, 0, TimeSpan.Zero))),
                ("sourceField", "kickoff"), ("amount", "3"), ("unit", "Hours")),
            TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().ShouldBe(present);
    }

    [Fact]
    public async Task CompositeDateTimeBuildsAnInstantFromSeparateDateAndHourFields()
    {
        var result = await new CompositeDateTimeFieldTransformer().Transform(
            null,
            TransformTestContext.With(
                TransformTestContext.Row(("gameDate", "2026-08-26"), ("gameHour", "19")),
                ("dateField", "gameDate"), ("hourField", "gameHour"), ("zone", "UTC")),
            TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldNotBeNull();
    }

    // FDW-10370: neither UTC nor the zone of the host is assumed for a value without an offset.
    [Fact]
    public async Task AValueWithoutAnOffsetIsRefusedUntilTheSourceTimeZoneIsGiven()
    {
        var written = new DateTime(2026, 8, 26, 10, 0, 0, DateTimeKind.Unspecified);
        var parsed = await new ParseDateTimeOffsetFieldTransformer().Transform("2026-08-26T10:00:00", TransformTestContext.With(), TestContext.Current.CancellationToken);
        var moved = await new TimezoneFieldTransformer().Transform(written, TransformTestContext.With(("zone", "UTC")), TestContext.Current.CancellationToken);
        var movedText = await new TimezoneFieldTransformer().Transform("2026-08-26T10:00:00", TransformTestContext.With(("zone", "UTC")), TestContext.Current.CancellationToken);

        parsed.IsFailure.ShouldBeTrue();
        parsed.CurrentMessage.ShouldNotBeNull().ShouldContain("sourceZone");
        moved.IsFailure.ShouldBeTrue();
        movedText.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task AValueWithoutAnOffsetIsReadInTheSourceTimeZone()
    {
        // August is daylight time in Eastern, UTC-4.
        var moment = new DateTimeOffset(2026, 8, 26, 14, 0, 0, TimeSpan.Zero);
        var parsed = await new ParseDateTimeOffsetFieldTransformer().Transform(
            "2026-08-26T10:00:00", TransformTestContext.With(("sourceZone", "Eastern")), TestContext.Current.CancellationToken);
        var moved = await new TimezoneFieldTransformer().Transform(
            new DateTime(2026, 8, 26, 10, 0, 0, DateTimeKind.Unspecified), TransformTestContext.With(("zone", "UTC"), ("sourceZone", "Eastern")), TestContext.Current.CancellationToken);

        parsed.ShouldHaveSucceeded().ShouldBeOfType<DateTimeOffset>().ShouldBe(moment);
        moved.ShouldHaveSucceeded().ShouldBeOfType<DateTimeOffset>().ShouldBe(moment);
    }

    [Fact]
    public async Task ATimeTheSourceTimeZoneSkipsIsRefusedAndATextThatIsNoDateIsNull()
    {
        // 02:30 does not exist in Eastern on 2026-03-08.
        var skipped = await new ParseDateTimeOffsetFieldTransformer().Transform(
            "2026-03-08T02:30:00", TransformTestContext.With(("sourceZone", "Eastern")), TestContext.Current.CancellationToken);
        var noDate = await new ParseDateTimeOffsetFieldTransformer().Transform("soon", TransformTestContext.With(), TestContext.Current.CancellationToken);

        skipped.IsFailure.ShouldBeTrue();
        noDate.HasSucceeded(out var noMoment).ShouldBeTrue();
        noMoment.ShouldBeNull();
    }
}
