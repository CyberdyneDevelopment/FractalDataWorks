using System;
using System.Collections.Generic;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.Tests.Operators;

/// <summary>
/// FDW-10361: a filter applied in memory compares two dates that carry an offset as moments and two that carry none as written. One of each is refused:
/// no time zone is assumed, neither UTC nor the host's.
/// </summary>
public sealed class FilterDateComparisonTests
{
    private static readonly string[] Comparisons = ["Equal", "NotEqual", "In", "NotIn", "LessThan", "LessThanOrEqual", "GreaterThan", "GreaterThanOrEqual"];

    private static readonly DateTimeOffset NewYear = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly DateTime Written = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    // 2026-01-01 in each form a row or a filter can hold it in: with an offset, always the same moment, or with none.
    private static object Value(string form) => form switch
    {
        "UtcOffset" => NewYear,
        "OtherOffset" => NewYear.ToOffset(TimeSpan.FromHours(-6)),
        "UtcDateTime" => NewYear.UtcDateTime,
        "LocalDateTime" => NewYear.LocalDateTime,
        "Date" => new DateOnly(2026, 1, 1),
        "DateTime" => Written,
        "DateText" => "2026-01-01",
        "DateTimeText" => "2026-01-01T00:00:00",
        "MomentText" => "2025-12-31T18:00:00-06:00",
        "UtcText" => "2026-01-01T00:00:00Z",
        _ => throw new ArgumentOutOfRangeException(nameof(form), form, "No such form of a date."),
    };

    private static FilterOperatorBase Named(string name) => (FilterOperatorBase)FilterOperators.ByName(name);

    private static bool Matches(string name, object? left, object? right)
    {
        Named(name).MixesOffsets(left, right).ShouldBeFalse();
        return Named(name).Matches(left, right);
    }

    [Theory]
    [InlineData("UtcOffset", "OtherOffset")]
    [InlineData("OtherOffset", "UtcDateTime")]
    [InlineData("UtcDateTime", "LocalDateTime")]
    [InlineData("LocalDateTime", "MomentText")]
    [InlineData("MomentText", "UtcOffset")]
    [InlineData("OtherOffset", "UtcText")]
    [InlineData("Date", "DateTime")]
    [InlineData("DateTime", "Date")]
    [InlineData("Date", "DateTimeText")]
    [InlineData("DateTime", "DateText")]
    [InlineData("DateText", "DateTime")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheSameDateMatchesInEveryFormOfItsKind(string row, string value)
    {
        Matches("Equal", Value(row), Value(value)).ShouldBeTrue();
        Matches("NotEqual", Value(row), Value(value)).ShouldBeFalse();
        Matches("In", Value(row), new List<object?> { null, Value(value) }).ShouldBeTrue();
        Matches("NotIn", Value(row), new List<object?> { Value(value) }).ShouldBeFalse();
        Matches("GreaterThanOrEqual", Value(row), Value(value)).ShouldBeTrue();
        Matches("LessThanOrEqual", Value(row), Value(value)).ShouldBeTrue();
        Matches("GreaterThan", Value(row), Value(value)).ShouldBeFalse();
        Matches("LessThan", Value(row), Value(value)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("UtcOffset", "Date")]
    [InlineData("UtcOffset", "DateTime")]
    [InlineData("UtcOffset", "DateText")]
    [InlineData("OtherOffset", "DateTimeText")]
    [InlineData("UtcDateTime", "DateTime")]
    [InlineData("LocalDateTime", "DateTime")]
    [InlineData("LocalDateTime", "Date")]
    [InlineData("MomentText", "DateTime")]
    [InlineData("UtcText", "Date")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ADateWithAnOffsetAndOneWithoutIsRefusedByEveryComparisonInEitherOrder(string withOffset, string without)
    {
        foreach (var name in Comparisons)
        {
            foreach (var (row, value) in new[] { (Value(withOffset), Value(without)), (Value(without), Value(withOffset)) })
            {
                Named(name).MixesOffsets(row, value).ShouldBeTrue($"{name}: {row} with {value}");
                Should.Throw<InvalidOperationException>(() => Named(name).Matches(row, value));

                var refused = FilterOffsets.Check(new FilterCondition { PropertyName = "SoldOn", Operator = Named(name), Value = value }, row, NullLogger.Instance);
                refused.Code.ShouldNotBeNull().Name.ShouldBe("DateOffsetsDiffer");
                refused.CurrentMessage.ShouldNotBeNull().ShouldContain("SoldOn");
            }
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AListIsRefusedWhenAnyOfItsValuesMixesWithTheRows()
    {
        Named("In").MixesOffsets(Written, new List<object?> { Written, NewYear }).ShouldBeTrue();
        Named("NotIn").MixesOffsets(Written, "2026-01-01, 2026-01-02T00:00:00Z").ShouldBeTrue();
        Matches("In", Written, "2026-03-04, 2026-01-01").ShouldBeTrue();
    }

    [Theory]
    [InlineData("UtcOffset")]
    [InlineData("OtherOffset")]
    [InlineData("LocalDateTime")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnotherMomentDoesNotMatch(string row)
    {
        Matches("Equal", Value(row), NewYear.AddHours(6)).ShouldBeFalse();
        Matches("NotEqual", Value(row), NewYear.AddSeconds(1)).ShouldBeTrue();
        Matches("LessThan", Value(row), NewYear.AddHours(1)).ShouldBeTrue();
        Matches("GreaterThan", Value(row), NewYear.AddHours(-1)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Date")]
    [InlineData("DateTime")]
    [InlineData("DateText")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnotherWrittenDateDoesNotMatch(string row)
    {
        Matches("Equal", Value(row), Written.AddDays(1)).ShouldBeFalse();
        Matches("LessThan", Value(row), Written.AddHours(1)).ShouldBeTrue();
        Matches("GreaterThan", Value(row), Written.AddHours(-1)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("1-2", "1/2")]
    [InlineData("2026-01-01", "2026-01-01T00:00:00Z")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TwoTextsAreEqualOnlyAsTextEvenWhenBothLookLikeADate(string row, string value)
    {
        Matches("Equal", row, value).ShouldBeFalse();
        Matches("Equal", row, row).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ADateNeverEqualsAValueThatIsNotOne()
    {
        foreach (var other in new object?[] { "west", 2026L, null })
        {
            Matches("Equal", NewYear, other).ShouldBeFalse();
            Matches("Equal", Written, other).ShouldBeFalse();
        }
    }
}
