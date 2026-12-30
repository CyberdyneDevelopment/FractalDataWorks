using Fdw.Commands.Data.Upserts;
using Fdw.Commands.Data.ValueSources;

namespace Fdw.Commands.Data.Tests.Loads;

/// <summary>
/// FDW-6637: each thing wrong with an upsert's options answers its own coded message, in the Validation band, so a caller, a log reader and the
/// result-code report can tell the reasons apart. Before, every reason was the text of one message, CMDDATA-62023.
/// </summary>
public sealed class UpsertOptionsReasonCodeTests
{
    [Fact]
    public void NoKeyColumnAnswersItsOwnCode() =>
        new UpsertOptions([], ["Name"], ["Name"]).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22050");

    [Fact]
    public void NoWriteColumnAnswersItsOwnCode() =>
        new UpsertOptions(["Code"], [], []).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22051");

    [Fact]
    public void AColumnListedTwiceAnswersItsOwnCode() =>
        new UpsertOptions(["Code", "code"], ["Name"], ["Code", "Name"]).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22052");

    [Fact]
    public void AKeyOrCompareColumnThatIsNotWrittenAnswersItsOwnCodeAndNamesTheColumn()
    {
        var problem = new UpsertOptions(["Code"], ["Name"], ["Code"]).FirstProblem().ShouldNotBeNull();

        problem.Code.ShouldBe("CMDDATA-22053");
        problem.Message.ShouldContain("Name");
    }

    [Fact]
    public void AnUnnamedVersioningColumnAnswersItsOwnCode() =>
        Versioned(new VersioningOptions(" ", "EffectiveTo")).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22054");

    [Fact]
    public void VersioningColumnsThatAreNotDifferentAnswerTheirOwnCode() =>
        Versioned(new VersioningOptions("Effective", "effective")).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22055");

    [Fact]
    public void AVersioningColumnThatIsAlsoWrittenAnswersItsOwnCode()
    {
        var options = new UpsertOptions(["Code"], ["Name"], ["Code", "Name", "EffectiveFrom"])
        {
            Versioning = new VersioningOptions("EffectiveFrom", "EffectiveTo"),
        };

        options.FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22056");
    }

    [Fact]
    public void AnIncompleteInsertOnlyRuleAnswersItsOwnCode() =>
        Versioned(new VersioningOptions("From", "To") { InsertOnlyRule = new InsertOnlyRule("", "x") })
            .FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22057");

    [Fact]
    public void AValueSourceColumnThatIsAlsoWrittenAnswersItsOwnCode() =>
        WithSources(new ColumnValueBinding("Name", new ConstantValueSource("x"))).FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22058");

    [Fact]
    public void AColumnWithTwoValueSourcesAnswersItsOwnCode() =>
        WithSources(new ColumnValueBinding("Stamp", new ConstantValueSource("x")), new ColumnValueBinding("stamp", new ConstantValueSource("y")))
            .FirstProblem().ShouldNotBeNull().Code.ShouldBe("CMDDATA-22059");

    private static UpsertOptions Versioned(VersioningOptions versioning) => new(["Code"], ["Name"], ["Code", "Name"]) { Versioning = versioning };

    private static UpsertOptions WithSources(params ColumnValueBinding[] sources) => new(["Code"], ["Name"], ["Code", "Name"]) { ValueSources = sources };
}
