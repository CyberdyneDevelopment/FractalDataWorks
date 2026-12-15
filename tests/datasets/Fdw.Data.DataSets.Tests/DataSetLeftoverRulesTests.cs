using System.Collections.Generic;
using System.Linq;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.DataSets.Tests;

/// <summary>
/// A change leaves nothing behind that the data set cannot keep (FDW-6807): joins, the statement of how the sources combine, a federation
/// strategy and option values, aggregates, and a field only a removed source mapped are refused, all in one answer, whatever the kind.
/// </summary>
public sealed class DataSetLeftoverRulesTests
{
    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AFieldOnlyTheRemovedSourceMappedIsRefusedGivingTheFieldAndTheSource()
    {
        var stored = new[] { Source("Orders", "Id", "Status"), Source("Customers", "Region") };

        var result = Judged(stored, Simple(Source("Orders", "Id", "Status"), "Id", "Status", "Region"));

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe("DATASETS-20042");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("field 'Region', mapped by source 'Customers' before this update");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AFieldRemovedWithItsSourcePasses() =>
        Judged([Source("Orders", "Id"), Source("Customers", "Region")], Simple(Source("Orders", "Id"), "Id")).IsSuccess.ShouldBeTrue();

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AFieldASourceThatStaysNowMapsPasses() =>
        Judged([Source("Orders", "Id"), Source("Customers", "Region")], Simple(Source("Orders", "Id", "Region"), "Id", "Region"))
            .IsSuccess.ShouldBeTrue();

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AFederatedJoinThatLosesAFieldsOnlySourceIsRefused()
    {
        var dataSet = new FederatedDataSetConfiguration
        {
            Name = "Sales",
            Implementation = "Federated",
            Fields = Fields("Id", "CustomerId", "Region"),
            Sources = [Source("Orders", "Id"), Source("Customers", "CustomerId")],
        };

        var result = Judged([Source("Orders", "Id"), Source("Customers", "CustomerId"), Source("Regions", "Region")], dataSet);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Regions");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AJoinThatGivesARemovedSourceIsListedOnADataSetThatStaysJoined()
    {
        var dataSet = new CompoundDataSetConfiguration
        {
            Name = "Sales",
            Implementation = "Compound",
            Sources = [Source("Orders"), Source("Customers")],
            SourceCombination = "Join",
            Joins =
            [
                new DataSetJoinConfiguration { LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = "Inner", Ordinal = 1 },
                new DataSetJoinConfiguration { LeftSourceName = "Orders", RightSourceName = "Regions", JoinType = "Left", Ordinal = 2 },
            ],
        };

        var result = Judged([Source("Orders"), Source("Customers"), Source("Regions")], dataSet);

        result.IsFailure.ShouldBeTrue();
        var message = result.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("the join of Orders and Regions (Left), which gives a removed source");
        message.ShouldNotContain("the join of Orders and Customers");
        message.ShouldNotContain("sourceCombination");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AggregatesGoingToAJoinedKindAreListed()
    {
        var dataSet = Simple(Source("Orders"));
        dataSet.Aggregates = [new DataSetAggregateConfiguration { AggregateColumnName = "Total" }];

        var result = DataSetLeftoverRules.Validate([Source("Orders")], dataSet, "Compound", NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the aggregates Total: remove them with aggregates: []");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AFederatedDataSetThatStatesNoStrategyHoldsNothingToRemove()
    {
        var dataSet = new FederatedDataSetConfiguration { Name = "Sales", Implementation = "Federated", Sources = [Source("Orders")] };

        DataSetLeftoverRules.Validate([Source("Orders"), Source("Customers")], dataSet, "Simple", NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void ACalculatedFieldNeedsNoMapping()
    {
        var dataSet = Simple(Source("Orders", "Id"), "Id");
        dataSet.Fields.Add(new DataSetFieldConfiguration { Name = "Label", CalculationName = "Concat" });

        Judged([Source("Orders", "Id"), Source("Customers", "Label")], dataSet).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AFieldNoSourceMappedBeforeIsLeftAsItWas() =>
        Judged([Source("Orders", "Id"), Source("Customers", "Region")], Simple(Source("Orders", "Id"), "Id", "Unmapped"))
            .IsSuccess.ShouldBeTrue();

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void ARemovalThatAlsoDropsAKeptSourcesMappingIsRefused()
    {
        var result = Judged([Source("Orders", "Id"), Source("Customers", "Region")], Simple(Source("Orders"), "Id"));

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("field 'Id', mapped by source 'Orders' before this update");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AReplacedMappingListThatDropsAFieldsMappingIsRefusedThoughNoSourceIsRemoved()
    {
        var result = Judged([Source("Orders", "Id")], Simple(Source("Orders"), "Id"));

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("field 'Id'");
    }

    private static IGenericResult Judged(DataSetSourceConfiguration[] stored, IDataSetImplementationConfiguration dataSet) =>
        DataSetLeftoverRules.Validate(stored, dataSet, dataSet.Implementation, NullLogger.Instance);

    private static SimpleDataSetConfiguration Simple(DataSetSourceConfiguration source, params string[] fields) => new()
    {
        Name = "Sales",
        Implementation = "Simple",
        Fields = Fields(fields),
        Sources = [source],
    };

    private static List<DataSetFieldConfiguration> Fields(params string[] names) =>
        [.. names.Select(name => new DataSetFieldConfiguration { Name = name })];

    private static DataSetSourceConfiguration Source(string name, params string[] mapped) => new()
    {
        Name = name,
        SourceName = name,
        Mappings = [.. mapped.Select(field => new DataSetFieldMappingConfiguration { LogicalFieldName = field, PhysicalFieldName = field })],
    };
}
