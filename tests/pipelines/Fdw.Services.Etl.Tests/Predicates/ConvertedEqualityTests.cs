using System.Collections.Generic;
using Fdw.Services.Etl.Predicates;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Predicates;

/// <summary>
/// FDW-8657: the conditions a converted data set's stored Equal and NotEqual are written as (GraphFilters) keep the rows the store keeps: a NotEqual leaves
/// out a null, as SQL's <c>&lt;&gt;</c> does, and an equality on a number compares the number, not its text.
/// </summary>
public sealed class ConvertedEqualityTests
{
    private static bool Keeps(string condition, object? value)
    {
        var parsed = RecordPredicates.Parse(condition, NullLogger.Instance);
        parsed.HasSucceeded(out var parsedValue).ShouldBeTrue(parsed.CurrentMessage);
        return parsedValue!.Evaluate(new Dictionary<string, object?>(System.StringComparer.OrdinalIgnoreCase) { ["K"] = value });
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8657")]
    [InlineData("b", true)]
    [InlineData("a", false)]
    [InlineData("A", false)]
    [InlineData(null, false)]
    public void ATextNotEqualKeepsWhatTheStoreKeepsAndLeavesOutANull(string? value, bool kept) =>
        Keeps("K != \"a\" and K != null", value).ShouldBe(kept);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8657")]
    public void ANumberEqualityComparesTheNumberNotItsText()
    {
        Keeps("K >= 1.5 and K <= 1.5", 1.50m).ShouldBeTrue("1.50 is 1.5 as a number, though not as text");
        Keeps("K >= 1.5 and K <= 1.5", 2m).ShouldBeFalse();
        Keeps("K >= 1.5 and K <= 1.5", null).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8657")]
    public void ANumberNotEqualLeavesOutANullAndTheEqualValue()
    {
        const string NotEqual = "K != null and not (K >= 1.5 and K <= 1.5)";
        Keeps(NotEqual, 2m).ShouldBeTrue();
        Keeps(NotEqual, 1.50m).ShouldBeFalse();
        Keeps(NotEqual, null).ShouldBeFalse();
    }

    // A stored filter states the DataTypes name Bool (DataSetFilters checks it at save); the conversion writes its Equal as the range below, as
    // SimpleToGraphTests states for ("Bool", "Equal", "true"), and its NotEqual with the null left out.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8657")]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, false)]
    public void AStoredBoolEqualKeepsTheRowsTheStoreKeeps(bool? value, bool kept) =>
        Keeps("K >= true and K <= true", value).ShouldBe(kept);

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8657")]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(null, false)]
    public void AStoredBoolNotEqualKeepsTheRowsTheStoreKeepsAndLeavesOutANull(bool? value, bool kept) =>
        Keeps("K != null and not (K >= true and K <= true)", value).ShouldBe(kept);
}
