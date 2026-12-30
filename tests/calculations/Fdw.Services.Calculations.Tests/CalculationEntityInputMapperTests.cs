using Fdw.Calculations.Endpoints.CalculationEntities;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Calculations.Tests;

/// <summary>
/// FDW-3228: create and update refuse an input that sends a member its kind does not declare, naming the members the kind takes; a member
/// that is null or empty is not sent, so a client that sends a read back is not refused. FDW-3246: they also refuse an input that leaves out
/// (null or empty) a member its kind requires, naming that member. FDW-3295: DataSet is the only kind.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "CoreFramework")]
public class CalculationEntityInputMapperTests
{
    [Fact]
    public void ADataSetInputThatSendsOnlyItsDataSetIsMapped()
    {
        var result = CalculationEntityInputMapper.ToInputs(
            [new CalculationEntityInputDto { InputAlias = "players", InputKind = "DataSet", DataSetName = "AfcPlayers" }], NullLogger<CalculationEntityInputMapperTests>.Instance);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldHaveSingleItem().DataSetName.ShouldBe("AfcPlayers");
    }

    [Theory]
    [InlineData("Scalar")]
    [InlineData("Container")]
    public void ARemovedKindIsRefusedNamingTheOfferedKind(string kind)
    {
        var result = CalculationEntityInputMapper.ToInputs(
            [new CalculationEntityInputDto { InputAlias = "in", InputKind = kind }], NullLogger<CalculationEntityInputMapperTests>.Instance);

        result.IsFailure.ShouldBeTrue();
        var refusal = result.Messages[^1];
        refusal.Code.ShouldBe("ENDPOINTS-21536");
        refusal.ShouldBeAssignableTo<IClientMessage>().ClientText.ShouldContain("DataSet");
    }

    [Fact]
    public void AnInputThatStatesNoKindIsRefused()
    {
        var result = CalculationEntityInputMapper.ToInputs(
            [new CalculationEntityInputDto { InputAlias = "x", DataSetName = "AfcPlayers" }], NullLogger<CalculationEntityInputMapperTests>.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldBe("ENDPOINTS-21536");
    }

    [Fact]
    public void AnUnknownKindIsStillRefusedAsAnUnknownKind()
    {
        var result = CalculationEntityInputMapper.ToInputs(
            [new CalculationEntityInputDto { InputAlias = "x", InputKind = "NoSuchKind", DataSetName = "AfcPlayers" }], NullLogger<CalculationEntityInputMapperTests>.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldBe("ENDPOINTS-21536");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void AnInputThatLeavesOutItsDataSetIsRefusedNamingIt(string? dataSetName)
    {
        var result = CalculationEntityInputMapper.ToInputs(
            [new CalculationEntityInputDto { InputAlias = "in", InputKind = "DataSet", DataSetName = dataSetName }],
            NullLogger<CalculationEntityInputMapperTests>.Instance);

        result.IsFailure.ShouldBeTrue();
        var refusal = result.Messages[^1];
        refusal.Code.ShouldBe("ENDPOINTS-21548");
        var text = refusal.ShouldBeAssignableTo<IClientMessage>().ClientText;
        text.ShouldContain("'in'");
        text.ShouldContain("'dataSetName'");
    }
}
