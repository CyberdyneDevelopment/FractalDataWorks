using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// A create or update states only what the data set's kind has (FDW-6807): a value the kind has no place for is refused, never ignored, and
/// the caller is told why.
/// </summary>
public sealed class DataSetKindPartsTests
{
    [Theory]
    [Trait("Category", "DataSets.FDW6807")]
    [InlineData(true, null)]
    [InlineData(false, "Union")]
    public void ADataSetOfOneSourceTakesNoJoinsAndNoStatementOfHowSourcesCombine(bool hasJoins, string? combination)
    {
        var result = DataSetQueryHelper.ValidateKindParts("Simple", hasJoins, false, combination, false, "Orders", NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe("DATASETS-20013");
        result.Code.FormatClientMessage(null).ShouldNotBeNull().ShouldContain("sourceCombination");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AnEmptyStatementOnADataSetOfOneSourcePasses() =>
        DataSetQueryHelper.ValidateKindParts("Simple", false, false, string.Empty, false, "Orders", NullLogger.Instance).IsSuccess.ShouldBeTrue();

    [Theory]
    [Trait("Category", "DataSets.FDW6807")]
    [InlineData("Simple")]
    [InlineData("Compound")]
    public void FederationOptionsOnADataSetThatDoesNotSpanStoresAreRefused(string implementation)
    {
        var result = DataSetQueryHelper.ValidateKindParts(implementation, false, false, null, true, "Orders", NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe("DATASETS-20004");
        result.Code.FormatClientMessage(null).ShouldNotBeNull().ShouldContain("federationOptions");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public void AFederatedDataSetTakesJoinsAStatementAndFederationOptions() =>
        DataSetQueryHelper.ValidateKindParts("Federated", true, false, "Join", true, "Orders", NullLogger.Instance).IsSuccess.ShouldBeTrue();
}
