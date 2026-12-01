using System;
using System.Linq;
using Fdw.Data.DataSets.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.DataSets.Tests;

/// <summary>
/// A join states the column pairs its type matches on (FDW-6808): at least one for a type that joins on a condition, none for a Cross join,
/// and both fields in every pair. No pair is assumed.
/// </summary>
public sealed class JoinColumnRulesTests
{
    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6808")]
    [InlineData("Inner")]
    [InlineData("Left")]
    [InlineData("Right")]
    [InlineData("Full")]
    public void AJoinOnAConditionWithNoColumnPairIsRefused(string joinType)
    {
        var result = JoinedDataSetRules.Validate(Joined(joinType), NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe("DATASETS-20043");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(joinType);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6808")]
    public void AJoinWithSeveralColumnPairsIsSaved()
    {
        var dataSet = Joined("Left", ("CustomerId", "Id"), ("Region", "Region"));

        CompoundMappingRules.Validate(dataSet, NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6808")]
    public void ACrossJoinWithNoColumnPairIsSaved()
    {
        CompoundMappingRules.Validate(Joined("Cross"), NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6808")]
    public void ACrossJoinThatStatesAColumnPairIsRefused()
    {
        var result = JoinedDataSetRules.Validate(Joined("Cross", ("CustomerId", "Id")), NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe("DATASETS-20044");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6808")]
    [InlineData("", "Region", "leftField")]
    [InlineData("Region", " ", "rightField")]
    public void APairThatLeavesAFieldBlankIsRefusedSayingWhich(string left, string right, string field)
    {
        var result = JoinedDataSetRules.Validate(Joined("Inner", ("CustomerId", "Id"), (left, right)), NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe("DATASETS-20045");
        var message = result.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("column pair 1");
        message.ShouldContain(field);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6808")]
    public void EveryPairOfACompoundJoinNeedsBothItsColumnsMapped()
    {
        var dataSet = Joined("Inner", ("CustomerId", "Id"), ("Warehouse", "Region"));

        var result = CompoundMappingRules.Validate(dataSet, NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe("DATASETS-20020");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Warehouse");
    }

    private static CompoundDataSetConfiguration Joined(string joinType, params (string Left, string Right)[] pairs) => new()
    {
        Name = "CustomerOrders",
        Implementation = "Compound",
        Fields = [new DataSetFieldConfiguration { Name = "CustomerId" }, new DataSetFieldConfiguration { Name = "CustomerName" }],
        Sources = [Source("Orders", "CustomerId", "Region"), Source("Customers", "Id", "CustomerName", "Region")],
        SourceCombination = "Join",
        Joins =
        [
            new DataSetJoinConfiguration
            {
                LeftSourceName = "Orders",
                RightSourceName = "Customers",
                JoinType = joinType,
                Columns = [.. pairs.Select((pair, ordinal) => new DataSetJoinColumnConfiguration { LeftFieldName = pair.Left, RightFieldName = pair.Right, Ordinal = ordinal })],
            },
        ],
    };

    private static DataSetSourceConfiguration Source(string name, params string[] fields) => new()
    {
        Name = name,
        SourceName = name,
        Mappings = [.. fields.Select(field => new DataSetFieldMappingConfiguration { Id = Guid.CreateVersion7(), Name = field, LogicalFieldName = field, PhysicalFieldName = field })],
    };
}
