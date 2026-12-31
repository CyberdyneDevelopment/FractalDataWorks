using Xunit;

namespace Fdw.Analyzers.Tests;

/// <summary>The set of result codes the analyzers and the code fix share (FDW-5806): what two contracts have in common.</summary>
public sealed class ResultCodeSetTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public void TwoSetsWithNothingInCommonIntersectInNothing()
    {
        var common = ResultCodeSet.Of(20000, 29999).Intersect(ResultCodeSet.Of(60000, 69999));

        Assert.True(common.IsEmpty);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public void OverlappingRangesIntersectInTheirOverlap()
    {
        var common = ResultCodeSet.Of(20000, 49999).Intersect(ResultCodeSet.Of(30000, 69999));

        Assert.Equal("30000-49999", common.ToText());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public void ARangeInsideAnotherIntersectsInItself()
    {
        var common = ResultCodeSet.Of(20000, 139999).Intersect(ResultCodeSet.Of(60000, 69999));

        Assert.Equal("60000-69999", common.ToText());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public void SetsOfSeveralRangesIntersectRangeByRange()
    {
        var contract = ResultCodeSet.Of([(20000, 39999), (50000, 119999), (150000, 159999)]);
        var narrower = ResultCodeSet.Of([(30000, 59999), (110000, 129999), (150000, 150000)]);

        var common = contract.Intersect(narrower);

        Assert.Equal("30000-39999;50000-59999;110000-119999;150000", common.ToText());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public void RangesThatOnlyTouchShareOneCodeOrNone()
    {
        Assert.Equal("29999", ResultCodeSet.Of(20000, 29999).Intersect(ResultCodeSet.Of(29999, 39999)).ToText());
        Assert.True(ResultCodeSet.Of(20000, 29999).Intersect(ResultCodeSet.Of(30000, 39999)).IsEmpty);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public void IntersectionIsTheSameEitherWayRoundAndWithTheEmptySet()
    {
        var left = ResultCodeSet.Of([(20000, 49999), (90000, 99999)]);
        var right = ResultCodeSet.Of([(30000, 59999), (90000, 109999)]);

        Assert.Equal(left.Intersect(right).ToText(), right.Intersect(left).ToText());
        Assert.True(left.Intersect(ResultCodeSet.Empty).IsEmpty);
        Assert.Equal(left.ToText(), left.Intersect(left).ToText());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Analyzer")]
    public void TheBandsTwoContractsShareAreTheBandsBothDeclare()
    {
        // 2 to 13 and 15, and 2, 3, 5 to 12 and 15 (the connections contracts of FDW-5822): what is in both.
        var wide = ResultCodeSet.Of([(20000, 139999), (150000, 159999)]);
        var narrow = ResultCodeSet.Of([(20000, 39999), (50000, 129999), (150000, 159999)]);

        Assert.Equal("20000-39999;50000-129999;150000-159999", wide.Intersect(narrow).ToText());
    }
}
