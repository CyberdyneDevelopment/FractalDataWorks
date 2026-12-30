using System.Linq;
using Fdw.Data.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.Tests.Expressions;

/// <summary>
/// FDW-8143: every container a query reads beside its own is listed, through its joins, its related rows conditions at any depth and a gathered join's filter:
/// the gateways resolve these and tag a cached answer with them, so a write to any of them drops it.
/// </summary>
public sealed class OtherContainerReadsTests
{
    private static RelatedRowsFilter Related(string container, IFilterNode? inner = null) =>
        new() { TargetContainerName = container, KeyConditions = [("Id", "ThingId")], TargetFilter = inner };

    private static JoinExpression Gathered(IFilterNode? filter) => new()
    {
        TargetContainerName = "Description",
        JoinType = "Left",
        JoinConditions = [("Id", "ThingId")],
        Gathered = new GatheredRows { Alias = "OwnDescription", OrderField = "Ordinal", TextField = "Text", Filter = filter },
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void RelatedContainersAtEveryDepthAndAGatheredJoinsAreListed()
    {
        var filter = new FilterExpression
        {
            Root = new FilterGroup { Operator = LogicalOperator.Or, Nodes = [Related("Description", Related("Further"))] },
        };

        OtherContainerReads.All(filter, [Gathered(Related("Language"))]).ShouldBe(["Description", "Description", "Further", "Language"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AQueryOfItsOwnContainerAloneReadsNoOther()
    {
        var filter = new FilterExpression { Root = new FilterCondition { PropertyName = "Name", Operator = new EqualOperator(), Value = "a" } };

        OtherContainerReads.All(filter, []).ShouldBeEmpty();
        OtherContainerReads.First(filter, []).ShouldBeNull();
        // A command that hands out no list of joins states none, as the translators read it.
        OtherContainerReads.All(filter, null).ShouldBeEmpty();
        OtherContainerReads.First(filter, null).ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheFirstOtherReadIsTheGatheredJoinThenARelatedRowsCondition()
    {
        OtherContainerReads.First(new FilterExpression { Root = Related("Related") }, [Gathered(null)]).ShouldBe("Description");
        OtherContainerReads.First(new FilterExpression { Root = Related("Related") }, []).ShouldBe("Related");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void ARelatedRowsConditionIsNotEvaluatedAgainstOneRow() =>
        Should.Throw<System.InvalidOperationException>(() => FilterNodeKinds.Matches(Related("Description"), _ => true));
}
