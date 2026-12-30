using System.Reflection;
using Fdw.Testing.Results.ResultFormatOptions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Testing.DataTests.Xunit.Tests;

/// <summary>FDW-9694: what a generated test calls, the classes the generator emits and the step check the build runs.</summary>
public sealed class DataTestFeatureRunTests
{
    private const string TooMany = "Feature: f\n  Scenario: too many\n    Given the data set \"Orders\"\n    Then \"Orders\" holds exactly 3 rows\n";

    [Fact]
    public void EachScenarioAndExamplesRowOfAListedFeatureIsATest()
    {
        var feature = typeof(DataTestFeatureRunTests).Assembly.GetTypes().Single(type => type.Name == "Features_OrdersTests");

        var tests = feature.GetMethods().Where(method => method.GetCustomAttribute<FactAttribute>() is not null).ToList();

        tests.Select(method => method.GetCustomAttribute<FactAttribute>()!.DisplayName).ShouldBe(
            [
                "The load holds its rows",
                "The load holds rows by a comparison (at least, 1)",
                "The load holds rows by a comparison (at most, 2)",
                "A keyword the project adds is read",
                "A scenario under a rule runs",
            ], ignoreOrder: true);
    }

    [Fact]
    public void EachKeyAndRequiredFieldOfAListedSchemaIsATest()
    {
        TestsOf("Schema_configurationSchema_Shop_dbo_CustomerTests").ShouldBe(
            [
                "Customer key PK_Customer holds each RowId once",
                "Customer key UQ_Customer_Id holds each Id once",
                "Customer.RowId is never empty",
                "Customer.Id is never empty",
                "Customer.IsCurrent is never empty",
            ], ignoreOrder: true);
        TestsOf("Schema_configurationSchema_Shop_dbo_CustomerNoteTests").ShouldBe(
            ["CustomerNote key FK_CustomerNote_Customer holds only a CustomerRowId that Customer holds"]);
    }

    [Fact]
    public void AFeatureThatIsNotListedGetsNoTest()
        => typeof(DataTestFeatureRunTests).Assembly.GetTypes().ShouldNotContain(type => type.Name.StartsWith("Unlisted_", StringComparison.Ordinal));

    [Fact]
    public async Task AFailingScenarioSaysWhichScenarioAndStep()
    {
        var feature = Feature(typeof(DataTestFeatureRunTests).Assembly, "failing.feature", TooMany);

        var ran = await DataTestFeatureRun.Scenario(feature, 2, TestContext.Current.CancellationToken);

        ran.IsSuccess.ShouldBeFalse();
        ran.CurrentMessage.ShouldNotBeNull().ShouldContain("too many");
        ran.CurrentMessage.ShouldContain("\"Orders\" holds exactly 3 rows");
    }

    [Fact]
    public async Task ARunWritesItsCucumberMessages()
    {
        var feature = Feature(
            typeof(DataTestFeatureRunTests).Assembly, "messages.feature",
            TooMany + "  Scenario: enough\n    Then \"Orders\" holds exactly 2 rows\n");

        await DataTestFeatureRun.Scenario(feature, 2, TestContext.Current.CancellationToken);
        await DataTestFeatureRun.Scenario(feature, 5, TestContext.Current.CancellationToken);

        var written = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "DataTestMessages", "messages.feature.ndjson"), TestContext.Current.CancellationToken);
        var read = ResultFormats.ByName("CucumberMessages").Read(written, NullLogger.Instance);
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.ShouldHaveSucceeded().Scenarios.Select(scenario => (scenario.Name, scenario.Outcome.Name))
            .ShouldBe([("too many", "Failed"), ("enough", "Passed")]);
    }

    [Fact]
    public async Task AnAssemblyWithNoConnectionFails()
    {
        var feature = Feature(typeof(DataTestFeatureRun).Assembly, "unconnected.feature", TooMany);

        var ran = await DataTestFeatureRun.Scenario(feature, 2, TestContext.Current.CancellationToken);

        ran.IsSuccess.ShouldBeFalse();
        ran.CurrentMessage.ShouldNotBeNull().ShouldContain("The connection is missing");
    }

    [Fact]
    public async Task TheStepCheckReportsAnUnreadStepAndARefusedGrammarAtTheirLines()
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(
                file, "Feature: f\n  Scenario: s\n    Given the data set\n    Sample the data set \"Orders\"\n",
                TestContext.Current.CancellationToken);

            var errors = Program.Errors(file, "en");

            errors.Count.ShouldBe(2);
            errors[0].ShouldStartWith($"{file}(3): error FDWDT003: ");
            errors[0].ShouldContain("Given");
            errors[1].ShouldStartWith($"{file}(4): error FDWDT003: ");
            errors[1].ShouldContain("Sample");
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static List<string?> TestsOf(string className)
        => [.. typeof(DataTestFeatureRunTests).Assembly.GetTypes().Single(type => type.Name == className).GetMethods()
            .Select(method => method.GetCustomAttribute<FactAttribute>()).OfType<FactAttribute>().Select(fact => fact.DisplayName)];

    private static DataTestFeatureFile Feature(Assembly tests, string uri, string text)
        => new(tests, uri, text, "en", "DataTestMessages");
}
