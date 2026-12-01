using Fdw.Services.Quality.Abstractions.TypeCollections.QualityRuleTypeOptions;

namespace Fdw.Services.Quality.Abstractions.Tests;

public class QualityRuleTypesTests
{

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Etl")]
    public void DistinctCountInRangeRuleTypeHasCorrectProperties()
    {
        // Act
        var rule = QualityRuleTypes.ByName("DistinctCountInRange");

        // Assert
        rule.ShouldNotBeNull();
        rule.Name.ShouldBe("DistinctCountInRange");
        rule.RequiresField.ShouldBeTrue();
        rule.SupportsMultipleFields.ShouldBeFalse();
        rule.RequiresParameters.ShouldBeTrue();
        rule.Description.ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [Trait("Priority", "P2")]
    [Trait("Category", "Etl")]
    [InlineData("NotNull", true, false, false)]
    [InlineData("Unique", true, false, false)]
    [InlineData("InRange", true, false, true)]
    [InlineData("MatchesPattern", true, false, true)]
    [InlineData("InReferenceSet", true, false, true)]
    [InlineData("RowCountInRange", false, false, true)]
    [InlineData("DistinctCountInRange", true, false, true)]
    [InlineData("NullPercentageBelow", true, false, true)]
    [InlineData("CustomExpression", true, false, true)]
    public void RuleTypeHasExpectedRequirements(
        string name,
        bool expectedRequiresField,
        bool expectedSupportsMultipleFields,
        bool expectedRequiresParameters)
    {
        // Act
        var rule = QualityRuleTypes.ByName(name);

        // Assert
        rule.ShouldNotBeNull();
        rule.RequiresField.ShouldBe(expectedRequiresField);
        rule.SupportsMultipleFields.ShouldBe(expectedSupportsMultipleFields);
        rule.RequiresParameters.ShouldBe(expectedRequiresParameters);
    }
}
