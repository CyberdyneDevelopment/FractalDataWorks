using System;
using Fdw.Data.DataSets.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.DataSets.Tests;

/// <summary>
/// The one move between kinds going down (FDW-6807): Compound and Federated to Simple, Federated to Compound and back, carrying what stays,
/// and refusing, with a list of it, what the kind has no place for.
/// </summary>
public sealed class DataSetKindMoveDownTests
{
    private static readonly Guid DataSetId = Guid.Parse("68070000-0000-0000-0000-000000000011");

    [Theory]
    [Trait("Category", "DataSets.FDW6807")]
    [InlineData("Compound")]
    [InlineData("Federated")]
    public void AJoinedDataSetThatHoldsNothingOfItsKindMovesToSimple(string stored)
    {
        IDataSetImplementationConfiguration dataSet = string.Equals(stored, "Compound", StringComparison.Ordinal)
            ? new CompoundDataSetConfiguration { SourceCombination = string.Empty }
            : new FederatedDataSetConfiguration();
        dataSet.Id = DataSetId;
        dataSet.Name = "Orders";
        dataSet.Implementation = stored;
        dataSet.Sources = [new DataSetSourceConfiguration { Name = "Orders", SourceName = "Orders" }];

        var moved = DataSetKindMove.To(dataSet, "Simple", NullLogger.Instance);

        moved.HasSucceeded(out var movedValue).ShouldBeTrue(moved.CurrentMessage);
        var simple = movedValue.ShouldBeOfType<SimpleDataSetConfiguration>();
        simple.Id.ShouldBe(DataSetId);
        simple.Sources.ShouldHaveSingleItem().SourceName.ShouldBe("Orders");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void ACompoundDataSetMovesToFederatedKeepingItsJoinsAndStatement()
    {
        var moved = DataSetKindMove.To(Joined(), "Federated", NullLogger.Instance);

        moved.HasSucceeded(out var movedValue).ShouldBeTrue(moved.CurrentMessage);
        var federated = movedValue.ShouldBeOfType<FederatedDataSetConfiguration>();
        federated.SourceCombination.ShouldBe("Join");
        federated.Joins.ShouldHaveSingleItem().RightSourceName.ShouldBe("Customers");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void JoinsLeftOnADataSetGoingToSimpleAreRefusedListingThem()
    {
        var moved = DataSetKindMove.To(Joined(), "Simple", NullLogger.Instance);

        moved.IsFailure.ShouldBeTrue();
        moved.Code!.Code.ShouldBe("DATASETS-20042");
        var message = moved.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("the join of Orders and Customers (Left)");
        message.ShouldContain("sourceCombination 'Join'");
        message.ShouldContain("joins: []");
    }

    [Theory]
    [Trait("Category", "DataSets.FDW6807")]
    [InlineData("Compound", "Parallel", false, "federationStrategy 'Parallel'")]
    [InlineData("Compound", null, true, "MaxParallelReads = 2")]
    [InlineData("Simple", "Parallel", false, "federationStrategy 'Parallel'")]
    [InlineData("Simple", null, true, "MaxParallelReads = 2")]
    public void AFederationStrategyOrOptionValueLeftBehindIsRefusedListingIt(string kind, string? strategy, bool option, string listed)
    {
        var federated = new FederatedDataSetConfiguration
        {
            Id = DataSetId,
            Name = "Orders",
            Implementation = "Federated",
            FederationStrategy = strategy,
            FederationOptions = option
                ? [new DataSetFederationOptionConfiguration { OptionName = "MaxParallelReads", OptionValue = "2" }]
                : [],
        };

        var moved = DataSetKindMove.To(federated, kind, NullLogger.Instance);

        moved.IsFailure.ShouldBeTrue();
        moved.Code!.Code.ShouldBe("DATASETS-20042");
        moved.CurrentMessage.ShouldNotBeNull().ShouldContain(listed);
    }

    private static CompoundDataSetConfiguration Joined() => new()
    {
        Id = DataSetId,
        Name = "Orders",
        Implementation = "Compound",
        SourceCombination = "Join",
        Joins = [new DataSetJoinConfiguration { LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = "Left", Ordinal = 1 }],
    };
}
