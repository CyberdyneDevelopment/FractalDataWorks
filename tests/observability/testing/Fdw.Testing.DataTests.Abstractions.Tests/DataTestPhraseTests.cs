using Fdw.Testing.DataTests.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Testing.DataTests.Abstractions.Tests;

/// <summary>FDW-9686: a keyword's grammar reads its text purely, into a typed step or a refusal that says which parameter and why.</summary>
public sealed class DataTestPhraseTests
{
    [Fact]
    public void AKeywordParsesTextWithNoDocumentAround()
    {
        var parsed = DataTestKeywords.ByName("Expect").Parse(new DataTestStepText("\"Orders\" to hold at most 5 rows", null, null), NullLogger.Instance);

        parsed.IsSuccess.ShouldBeTrue();
        var step = parsed.ShouldHaveSucceeded().ShouldBeOfType<DataTestRowCountStep>();
        step.Comparison.ShouldBe(DataTestRowCountComparisons.AtMost);
        step.Comparison.Holds(5, step.Count).ShouldBeTrue();
        step.Comparison.Holds(6, step.Count).ShouldBeFalse();
    }

    [Fact]
    public void AComparisonThatIsNoneOfTheDeclaredOnesIsRefusedNamingTheParameter()
    {
        var parsed = DataTestKeywords.ByName("Then").Parse(new DataTestStepText("\"Orders\" holds about 5 rows", null, null), NullLogger.Instance);

        parsed.IsSuccess.ShouldBeFalse();
        var reason = parsed.Messages[parsed.Messages.Count - 1];
        reason.Code.ShouldBe("DATATEST-21009");
        reason.Message.ShouldContain("'comparison' takes a comparison");
        reason.Message.ShouldContain("'about' is none of them");
    }

    [Fact]
    public void ADataTableUnderAStepWhosePhraseReadsNoneIsRefused()
    {
        var table = new DataTestTable([["OrderId"], ["1"]]);
        var parsed = DataTestKeywords.ByName("Given").Parse(new DataTestStepText("the data set \"Orders\"", table, null), NullLogger.Instance);

        parsed.IsSuccess.ShouldBeFalse();
        parsed.Messages[parsed.Messages.Count - 1].Code.ShouldBe("DATATEST-21003");
    }

    [Fact]
    public void TheConnectionDataTypeReadsANameAndResolvesNothing()
    {
        var read = DataTestParameterDataTypes.connection.ReadText("connection", "\"WarehouseDb\"", NullLogger.Instance);

        read.IsSuccess.ShouldBeTrue();
        read.ShouldHaveSucceeded().ShouldBe("WarehouseDb");
    }
}
