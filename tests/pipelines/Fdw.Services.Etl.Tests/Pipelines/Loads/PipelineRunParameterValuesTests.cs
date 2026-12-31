using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Pipelines.Loads;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Pipelines.Loads;

/// <summary>
/// Tests for <see cref="PipelineRunParameterValues"/> (FDW-1109): what a trigger or schedule may supply, read as the
/// declared type, with every refusal naming the parameter.
/// </summary>
public sealed class PipelineRunParameterValuesTests
{
    private static PipelineParameterConfiguration Declared(string name, string type, bool required = false) =>
        new() { Name = name, ParameterType = type, IsRequired = required };

    private static List<KeyValuePair<string, string>> Supplied(params (string Name, string Value)[] pairs) =>
        pairs.Select(p => new KeyValuePair<string, string>(p.Name, p.Value)).ToList();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ResolveReadsEachValueAsItsDeclaredType()
    {
        // Arrange
        IList<PipelineParameterConfiguration> declared =
        [
            Declared("Region", "String"), Declared("Limit", "Int64"), Declared("Rate", "Decimal"), Declared("Since", "DateTimeOffset"), Declared("Full", "Bool"),
        ];
        var supplied = Supplied(("Region", "EU"), ("Limit", "10"), ("Rate", "0.25"), ("Since", "2026-01-01T00:00:00Z"), ("Full", "true"));

        // Act
        var result = PipelineRunParameterValues.Resolve(declared, supplied, NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!["Region"].ShouldBe("EU");
        resultValue["Limit"].ShouldBe(10L);
        resultValue["Rate"].ShouldBe(0.25m);
        resultValue["Since"].ShouldBe(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        resultValue["Full"].ShouldBe(true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ResolveMatchesNamesIgnoringCase()
    {
        // Act
        var result = PipelineRunParameterValues.Resolve([Declared("Region", "String")], Supplied(("region", "EU")), NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!["REGION"].ShouldBe("EU");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ResolveRefusesAnUndeclaredName()
    {
        // Act
        var result = PipelineRunParameterValues.Resolve([Declared("Region", "String")], Supplied(("Other", "x")), NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20201");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Other");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ResolveRefusesAnyNameWhenThePipelineDeclaresNone()
    {
        // Act
        var result = PipelineRunParameterValues.Resolve(null, Supplied(("Region", "EU")), NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20201");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ResolveRefusesAParameterSuppliedTwice()
    {
        // Act
        var result = PipelineRunParameterValues.Resolve(
            [Declared("Region", "String")], Supplied(("Region", "EU"), ("region", "US")), NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20202");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ResolveRefusesAMissingRequiredParameterAndNamesIt()
    {
        // Act
        var result = PipelineRunParameterValues.Resolve(
            [Declared("Region", "String", required: true), Declared("Limit", "Int64")], Supplied(("Limit", "5")), NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20203");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Region");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ResolveLeavesAnAbsentOptionalParameterAbsent()
    {
        // Act
        var result = PipelineRunParameterValues.Resolve([Declared("Limit", "Int64")], [], NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert: no default is invented
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.ContainsKey("Limit").ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ResolveRefusesATextThatIsNotAValueOfTheDeclaredType()
    {
        // Act
        var result = PipelineRunParameterValues.Resolve([Declared("Limit", "Int64")], Supplied(("Limit", "ten")), NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20204");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Limit");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Int64");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ResolveAcceptsTheReservedWatermarkAsADateTimeOffsetOverride()
    {
        // Act
        var result = PipelineRunParameterValues.Resolve(null, Supplied(("LastSuccessfulRun", "2026-05-01T00:00:00Z")), NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue![PipelineRunParameterValues.LastSuccessfulRun].ShouldBe(new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ResolveRefusesAWatermarkOverrideThatIsNotADateTimeOffset()
    {
        // Act
        var result = PipelineRunParameterValues.Resolve(null, Supplied(("LastSuccessfulRun", "yesterday")), NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20204");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void VerifyAcceptsTypedValuesOfTheDeclaredTypes()
    {
        // Arrange
        var values = new Dictionary<string, object?> { ["Limit"] = 10L, ["Region"] = "EU" };

        // Act
        var result = PipelineRunParameterValues.Verify([Declared("Limit", "Int64"), Declared("Region", "String", required: true)], values, NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void VerifyRefusesAValueOfTheWrongClrType()
    {
        // Arrange: an int where the declared Int is a long
        var values = new Dictionary<string, object?> { ["Limit"] = 10 };

        // Act
        var result = PipelineRunParameterValues.Verify([Declared("Limit", "Int64")], values, NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20204");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void VerifyRefusesAnUndeclaredNameAndANullValue()
    {
        // Act
        var undeclared = PipelineRunParameterValues.Verify([Declared("Limit", "Int64")], new Dictionary<string, object?> { ["Other"] = 1L }, NullLogger<PipelineRunParameterValuesTests>.Instance);
        var nullValue = PipelineRunParameterValues.Verify([Declared("Limit", "Int64")], new Dictionary<string, object?> { ["Limit"] = null }, NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        undeclared.Messages[^1].Code.ShouldBe("PIPELINERUN-20201");
        nullValue.Messages[^1].Code.ShouldBe("PIPELINERUN-20204");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void VerifyRefusesAMissingRequiredParameterWhenNothingWasSupplied()
    {
        // Act
        var result = PipelineRunParameterValues.Verify([Declared("Region", "String", required: true)], null, NullLogger<PipelineRunParameterValuesTests>.Instance);

        // Assert
        result.IsSuccess.ShouldBeFalse();
        result.Messages[^1].Code.ShouldBe("PIPELINERUN-20203");
    }
}
