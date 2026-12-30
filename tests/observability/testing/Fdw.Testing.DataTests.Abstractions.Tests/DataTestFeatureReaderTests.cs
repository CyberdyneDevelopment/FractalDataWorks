using System.Linq;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Abstractions.Tests.TestKeywords;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Testing.DataTests.Abstractions.Tests;

/// <summary>
/// FDW-9686: a feature text reads into a <see cref="DataTestDocument"/>, each pickle step bound by its keyword or Undefined with the reason.
/// </summary>
public sealed class DataTestFeatureReaderTests
{
    private const string BackgroundAndOutline = """
        @suite
        Feature: Orders load once a day
          Background:
            Given the data set "Orders"

          @nightly
          Scenario Outline: counts of <set>
            When the pipeline "LoadOrders" has run
            Then "<set>" holds at least <n> rows
            And no rows of "<set>" match Price < 0

            @cases
            Examples:
              | set    | n |
              | Orders | 1 |
              | Quotes | 2 |

          Scenario: compare
            Compare the data set "Orders" to the data set "OrdersCopy"
            But the data set "Quotes" to the data set "QuotesCopy"
        """;

    [Fact]
    public void AFeatureWithABackgroundAndAnOutlineReadsIntoOnePicklePerScenarioAndExamplesRow()
    {
        var document = Read(BackgroundAndOutline);

        document.GherkinDocument.Feature.Name.ShouldBe("Orders load once a day");
        document.Pickles.Select(pickle => pickle.Name).ShouldBe(["counts of Orders", "counts of Quotes", "compare"]);
        document.UndefinedSteps.ShouldBeEmpty();

        var orders = document.Pickles[0];
        orders.Tags.AsEnumerable().ShouldBe(["@suite", "@nightly", "@cases"]);
        orders.Steps.Count.ShouldBe(4);
        orders.Steps[0].Step.ShouldBeOfType<DataTestDataSetStep>().DataSet.ShouldBe("Orders");
        orders.Steps[1].Step.ShouldBeOfType<DataTestPipelineRunStep>().Pipeline.ShouldBe("LoadOrders");
        var count = orders.Steps[2].Step.ShouldBeOfType<DataTestRowCountStep>();
        count.DataSet.ShouldBe("Orders");
        count.Comparison.ShouldBe(DataTestRowCountComparisons.AtLeast);
        count.Count.ShouldBe(1);
        orders.Steps[3].Step.ShouldBeOfType<DataTestNoRowsMatchStep>().Filter.ShouldBe("Price < 0");

        var quotes = document.Pickles[1].Steps[2].Step.ShouldBeOfType<DataTestRowCountStep>();
        quotes.DataSet.ShouldBe("Quotes");
        quotes.Count.ShouldBe(2);
        document.Pickles[2].Tags.AsEnumerable().ShouldBe(["@suite"]);
        document.Pickles[2].Steps[0].Step.ShouldBeOfType<DataTestDataSetStep>();
    }

    [Fact]
    public void GivenReadsEachOfItsPhrases()
    {
        var steps = Steps("""
            Given the data set "Orders"
            Given a scratch container "Seed" with these rows
              | OrderId | Price |
              | 1       | 5     |
            Given a parameter "region" is "west"
            Given the connection "WarehouseDb"
            """);

        steps[0].ShouldBeOfType<DataTestDataSetStep>().DataSet.ShouldBe("Orders");
        var scratch = steps[1].ShouldBeOfType<DataTestScratchContainerStep>();
        scratch.Container.ShouldBe("Seed");
        scratch.Rows.Header.AsEnumerable().ShouldBe(["OrderId", "Price"]);
        scratch.Rows.Body.Count.ShouldBe(1);
        var parameter = steps[2].ShouldBeOfType<DataTestParameterStep>();
        parameter.Parameter.ShouldBe("region");
        parameter.Value.ShouldBe("west");
        steps[3].ShouldBeOfType<DataTestConnectionStep>().Connection.ShouldBe("WarehouseDb");
    }

    [Fact]
    public void WhenReadsEachOfItsPhrases()
    {
        var steps = Steps("""
            When the data set "Orders" is read
            When the pipeline "LoadOrders" has run
            """);

        steps[0].ShouldBeOfType<DataTestDataSetReadStep>().DataSet.ShouldBe("Orders");
        steps[1].ShouldBeOfType<DataTestPipelineRunStep>().Pipeline.ShouldBe("LoadOrders");
    }

    [Fact]
    public void ThenReadsEachOfItsPhrases()
    {
        var steps = Steps("""
            Then "Orders" holds exactly 1 row
            Then "Orders" holds at most 10 rows
            Then no rows of "Orders" match Price < 0 and Region = 'west'
            Then the column "Status" of "Orders" equals "Open"
            """);

        var one = steps[0].ShouldBeOfType<DataTestRowCountStep>();
        one.Comparison.ShouldBe(DataTestRowCountComparisons.Exactly);
        one.Count.ShouldBe(1);
        steps[1].ShouldBeOfType<DataTestRowCountStep>().Comparison.ShouldBe(DataTestRowCountComparisons.AtMost);
        steps[2].ShouldBeOfType<DataTestNoRowsMatchStep>().Filter.ShouldBe("Price < 0 and Region = 'west'");
        var column = steps[3].ShouldBeOfType<DataTestColumnEqualsStep>();
        column.Column.ShouldBe("Status");
        column.DataSet.ShouldBe("Orders");
        column.Value.ShouldBe("Open");
    }

    [Fact]
    public void ThenReadsAContainerByItsAddress()
    {
        var steps = Steps("""
            Then no two rows of the container "Warehouse/dbo/Orders" share "OrderId, Line"
            Then no two rows of the container "Warehouse/dbo/Orders" that match IsCurrent == true AND IsDeleted == false share "Id"
            Then no row of the container "Warehouse/dbo/Orders" is empty in "Price"
            Then every "CustomerId" of the container "Warehouse/dbo/Orders" is held by "Id" of the container "Crm/dbo/Customers"
            """);

        var every = steps[0].ShouldBeOfType<DataTestNoRepeatedValuesStep>();
        every.Address.DataStore.ShouldBe("Warehouse");
        every.Address.Path.ShouldBe("dbo");
        every.Address.Container.ShouldBe("Orders");
        every.Fields.AsEnumerable().ShouldBe(["OrderId", "Line"]);
        every.Filter.ShouldBeNull();
        var current = steps[1].ShouldBeOfType<DataTestNoRepeatedValuesStep>();
        current.Filter.ShouldBe("IsCurrent == true AND IsDeleted == false");
        current.Fields.AsEnumerable().ShouldBe(["Id"]);
        steps[2].ShouldBeOfType<DataTestNoEmptyFieldStep>().Field.ShouldBe("Price");
        var reference = steps[3].ShouldBeOfType<DataTestReferencedValuesStep>();
        reference.Address.ToString().ShouldBe("Warehouse/dbo/Orders");
        reference.Fields.AsEnumerable().ShouldBe(["CustomerId"]);
        reference.ReferencedAddress.ToString().ShouldBe("Crm/dbo/Customers");
        reference.ReferencedFields.AsEnumerable().ShouldBe(["Id"]);
    }

    [Theory]
    [InlineData("no row of the container \"Orders\" is empty in \"Price\"", "DATATEST-21013")]
    [InlineData("no row of the container \"Warehouse//Orders\" is empty in \"Price\"", "DATATEST-21013")]
    [InlineData("no two rows of the container \"Warehouse/dbo/Orders\" share \"OrderId,\"", "DATATEST-21014")]
    public void AnAddressOrFieldsThatCannotBeReadAreRefused(string text, string code)
    {
        var parsed = DataTestKeywords.ByName("Then").Parse(new DataTestStepText(text, null, null), NullLogger<DataTestFeatureReaderTests>.Instance);

        parsed.IsSuccess.ShouldBeFalse();
        parsed.Messages[parsed.Messages.Count - 1].Code.ShouldBe(code);
    }

    [Fact]
    public void CompareAndExpectReadTheirPhrases()
    {
        var steps = Steps("""
            Compare the data set "Orders" to the data set "OrdersCopy"
            Expect "Orders" to hold at least 1 row
            Expect "Orders" to pass the rule "NoNegativePrices"
            """);

        var compare = steps[0].ShouldBeOfType<DataTestCompareStep>();
        compare.DataSet.ShouldBe("Orders");
        compare.ComparedDataSet.ShouldBe("OrdersCopy");
        steps[1].ShouldBeOfType<DataTestRowCountStep>().Comparison.ShouldBe(DataTestRowCountComparisons.AtLeast);
        var rule = steps[2].ShouldBeOfType<DataTestQualityRuleStep>();
        rule.DataSet.ShouldBe("Orders");
        rule.Rule.ShouldBe("NoNegativePrices");
    }

    [Fact]
    public void AStepWhoseFirstWordNoKeywordReadsIsUndefinedWithTheReason()
    {
        var pickle = Read(Scenario("""
            Given the data set "Orders"
            Sample the data set "Orders"
            """)).Pickles[0];

        var sample = pickle.Steps[1];
        sample.IsUndefined.ShouldBeTrue();
        sample.Word.ShouldBe("Sample");
        sample.Keyword.ShouldBeNull();
        sample.Reason!.Message.ShouldContain("No keyword reads 'Sample'");
        sample.Reason!.Code.ShouldBe("DATATEST-21104");
        pickle.Steps[0].IsUndefined.ShouldBeFalse();
    }

    [Fact]
    public void AKeywordWhoseGrammarRefusesTheRestIsUndefinedWithTheKeywordAndTheReason()
    {
        var steps = Read(Scenario("""
            When the data set "Orders" is eaten
            Then "Orders" holds at least many rows
            Given the data set Orders
            Given a scratch container "Seed" with these rows
            """)).Pickles[0].Steps;

        steps.ShouldAllBe(step => step.IsUndefined);
        steps[0].Keyword!.Name.ShouldBe("When");
        steps[0].Reason!.Message.ShouldContain("'When' does not read 'the data set \"Orders\" is eaten'");
        steps[1].Keyword!.Name.ShouldBe("Then");
        steps[1].Reason!.Message.ShouldContain("'count' takes a whole number, and 'many' is not one");
        steps[2].Reason!.Message.ShouldContain("'dataSet' takes a value in double quotes");
        steps[3].Reason!.Message.ShouldContain("needs the parameter 'rows'");
    }

    [Fact]
    public void AFeatureWithUndefinedStepsStillReads()
    {
        var document = Read(Scenario("""
            Given the data set "Orders"
            Sample something nobody reads yet
            """));

        document.Pickles.Count.ShouldBe(1);
        document.UndefinedSteps.Count.ShouldBe(1);
        document.Pickles[0].HasUndefinedSteps.ShouldBeTrue();
    }

    [Fact]
    public void AndButAndTheBulletTakeTheKeywordAndRoleOfTheStepBeforeThem()
    {
        var steps = Read(Scenario("""
            Given the data set "Orders"
            * a parameter "region" is "west"
            Compare the data set "Orders" to the data set "OrdersCopy"
            And the data set "Quotes" to the data set "QuotesCopy"
            Then "Orders" holds exactly 3 rows
            But no rows of "Orders" match Price < 0
            """)).Pickles[0].Steps;

        steps.ShouldAllBe(step => !step.IsUndefined);
        steps[1].Word.ShouldBe("*");
        steps[1].Keyword!.Name.ShouldBe("Given");
        steps[1].Role.ShouldBe(DataTestStepRoles.Context);
        steps[1].Step.ShouldBeOfType<DataTestParameterStep>();
        steps[3].Word.ShouldBe("And");
        steps[3].Keyword!.Name.ShouldBe("Compare");
        steps[3].Role.ShouldBe(DataTestStepRoles.Action);
        steps[3].Step.ShouldBeOfType<DataTestCompareStep>().DataSet.ShouldBe("Quotes");
        steps[5].Keyword!.Name.ShouldBe("Then");
        steps[5].Role.ShouldBe(DataTestStepRoles.Outcome);
    }

    [Fact]
    public void AConjunctionWithNoStepBeforeItIsUndefined()
    {
        var step = Read(Scenario("""
            And the data set "Orders"
            """)).Pickles[0].Steps[0];

        step.IsUndefined.ShouldBeTrue();
        step.Keyword.ShouldBeNull();
        step.Reason!.Code.ShouldBe("DATATEST-21105");
    }

    [Fact]
    public void AKeywordAHostAddsAsAnOptionReadsItsScenario()
    {
        DataTestKeywords.ByName("Verify").ShouldBeOfType<VerifyDataTestKeyword>();

        var step = Read(Scenario("""
            Given the data set "Orders"
            Verify "Orders" has no duplicate "OrderId"
            """)).Pickles[0].Steps[1];

        step.IsUndefined.ShouldBeFalse();
        step.Keyword!.Name.ShouldBe("Verify");
        step.Role.ShouldBe(DataTestStepRoles.Outcome);
        var verify = step.Step.ShouldBeOfType<DuplicateFreeStep>();
        verify.DataSet.ShouldBe("Orders");
        verify.Column.ShouldBe("OrderId");
    }

    [Fact]
    public void AKeywordStatesTheParametersItsPhrasesRead()
    {
        DataTestKeywords.ByName("Given").Parameters.Select(parameter => parameter.Name)
            .ShouldBe(["dataSet", "container", "rows", "parameter", "value", "connection"]);
        DataTestParameters.connection.DataType.ShouldBe(DataTestParameterDataTypes.connection);
        DataTestParameters.rows.DataType.ReadsTable.ShouldBeTrue();
        DataTestParameters.count.Required.ShouldBeTrue();
    }

    [Fact]
    public void ATextThatIsNotGherkinIsRefused()
    {
        var read = DataTestFeatureReader.Read(Vocabulary(), new DataTestSource("bad.feature", "Scenario: no feature above me", "en"), NullLogger<DataTestFeatureReaderTests>.Instance);

        read.IsSuccess.ShouldBeFalse();
        read.Messages[read.Messages.Count - 1].Code.ShouldBe("DATATEST-21102");
    }

    [Fact]
    public void AFeatureInALanguageNoKeywordStatesWordsForIsRefused()
    {
        var read = DataTestFeatureReader.Read(Vocabulary(), new DataTestSource("fr.feature", "Fonctionnalité: f", "fr"), NullLogger<DataTestFeatureReaderTests>.Instance);

        read.IsSuccess.ShouldBeFalse();
        read.Messages[read.Messages.Count - 1].Code.ShouldBe("DATATEST-21101");
    }

    private static string Scenario(string steps)
        => "Feature: f\n  Scenario: s\n" + string.Join("\n", steps.Split('\n').Select(line => "    " + line));

    private static System.Collections.Generic.IReadOnlyList<IDataTestStep?> Steps(string steps)
    {
        var pickle = Read(Scenario(steps)).Pickles.ShouldHaveSingleItem();
        pickle.Steps.ShouldAllBe(step => !step.IsUndefined);
        return [.. pickle.Steps.Select(step => step.Step)];
    }

    private static DataTestDocument Read(string feature)
    {
        var read = DataTestFeatureReader.Read(Vocabulary(), new DataTestSource("test.feature", feature, "en"), NullLogger<DataTestFeatureReaderTests>.Instance);
        read.IsSuccess.ShouldBeTrue();
        return read.ShouldHaveSucceeded();
    }

    private static DataTestVocabulary Vocabulary()
    {
        var vocabulary = DataTestVocabulary.FromKeywords(NullLogger<DataTestFeatureReaderTests>.Instance);
        vocabulary.IsSuccess.ShouldBeTrue();
        return vocabulary.ShouldHaveSucceeded();
    }
}
