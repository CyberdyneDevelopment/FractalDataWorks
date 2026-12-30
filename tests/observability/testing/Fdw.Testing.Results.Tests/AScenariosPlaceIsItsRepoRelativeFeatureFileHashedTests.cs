using System.Security.Cryptography;
using System.Text;
using Fdw.Results;
using Fdw.Testing.Results.Abstractions;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;
using Fdw.Testing.Results.ResultFormatOptions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Testing.Results.Tests;

/// <summary>
/// A scenario is the same from run to run by its place (FDW-9685): its feature file made repo-relative with forward slashes, whatever form
/// the runner wrote it in, its name as the file writes it and its Outline ordinals, hashed (SHA-256, lower-case hex). A path that has no
/// place in the repository is refused stating it, never guessed.
/// </summary>
public sealed class AScenariosPlaceIsItsRepoRelativeFeatureFileHashedTests
{
    private static readonly FeaturePathRoots RepositoryRoot = new() { RelativeTo = string.Empty };

    [Fact]
    public void APathAlreadyRepoRelativeIsKeptAsWrittenAndHashedAsTechComHashedIt()
    {
        var path = ScenarioPlaces.FeaturePath("Features/Add.feature", RepositoryRoot, NullLogger<AScenariosPlaceIsItsRepoRelativeFeatureFileHashedTests>.Instance);

        path.IsSuccess.ShouldBeTrue(Said(path));
        path.ShouldHaveSucceeded().ShouldBe("Features/Add.feature");

        // TechCom's key before the move: the place joined by line feeds, an ordinal of none written as nothing.
        ScenarioPlaces.Key("Features/Add.feature", "Add <a>", 1, 2).ShouldBe(Sha("Features/Add.feature\nAdd <a>\n1\n2"));
        ScenarioPlaces.Key("Features/Add.feature", "Add", null, null).ShouldBe(Sha("Features/Add.feature\nAdd\n\n"));
    }

    [Theory]
    [InlineData(@"Features\Add.feature", "", null, "Features/Add.feature")]
    [InlineData("./Features/Add.feature", "", null, "Features/Add.feature")]
    [InlineData("Features/Add.feature", "public/tests/Fdw.Data.Options.Tests", null, "public/tests/Fdw.Data.Options.Tests/Features/Add.feature")]
    [InlineData(@"Features\Add.feature", @"public\tests\Fdw.Data.Options.Tests\", null, "public/tests/Fdw.Data.Options.Tests/Features/Add.feature")]
    [InlineData(@"C:\build\fdw\public\tests\X\Features\Add.feature", "", @"C:\build\fdw", "public/tests/X/Features/Add.feature")]
    [InlineData(@"c:\BUILD\fdw\public\tests\X\Features\Add.feature", "", @"C:\build\fdw\", "public/tests/X/Features/Add.feature")]
    [InlineData("/builds/fdw/public/tests/X/Features/Add.feature", "", "/builds/fdw", "public/tests/X/Features/Add.feature")]
    [InlineData("file:///C:/build/fdw/public/tests/X/Features/Add.feature", "", @"C:\build\fdw", "public/tests/X/Features/Add.feature")]
    [InlineData("file:///builds/fdw/public/tests/X/Features/My%20Add.feature", "", "/builds/fdw/", "public/tests/X/Features/My Add.feature")]
    public void EachFormARunnerWritesBecomesTheSameRepoRelativePath(string uri, string relativeTo, string? checkoutRoot, string expected)
    {
        var path = ScenarioPlaces.FeaturePath(uri, new FeaturePathRoots { RelativeTo = relativeTo, CheckoutRoot = checkoutRoot }, NullLogger<AScenariosPlaceIsItsRepoRelativeFeatureFileHashedTests>.Instance);

        path.IsSuccess.ShouldBeTrue(Said(path));
        path.ShouldHaveSucceeded().ShouldBe(expected);
    }

    [Theory]
    [InlineData("/builds/fdw/Features/Add.feature", null)]
    [InlineData(@"C:\build\fdw\Features\Add.feature", null)]
    [InlineData("/elsewhere/Features/Add.feature", "/builds/fdw")]
    [InlineData("/builds/fdw-other/Features/Add.feature", "/builds/fdw")]
    [InlineData("/Builds/fdw/Features/Add.feature", "/builds/fdw")]
    [InlineData("/builds/fdw/Features/../../Add.feature", "/builds/fdw")]
    [InlineData("../Features/Add.feature", null)]
    [InlineData("classpath:features/Add.feature", null)]
    public void APathWithNoPlaceInTheRepositoryRefusesStatingIt(string uri, string? checkoutRoot)
    {
        var path = ScenarioPlaces.FeaturePath(uri, new FeaturePathRoots { RelativeTo = string.Empty, CheckoutRoot = checkoutRoot }, NullLogger<AScenariosPlaceIsItsRepoRelativeFeatureFileHashedTests>.Instance);

        path.IsFailure.ShouldBeTrue();
        Said(path).ShouldContain(uri);
    }

    [Fact]
    public void EveryScenarioOfARunGetsItsOwnKeyOverItsRepoRelativeFeatureFile()
    {
        var placed = Placed(CucumberFixtures.Read("reqnroll-passed-r282.ndjson"), RepositoryRoot);

        placed.Format.ShouldBe("cucumber-messages");
        placed.Scenarios.Count.ShouldBe(55);
        placed.Scenarios.Select(s => s.PlaceKey).Distinct(StringComparer.Ordinal).Count().ShouldBe(55);
        placed.Scenarios.ShouldAllBe(s => s.FeaturePath == s.Reading.FeatureUri);
        placed.Scenarios.ShouldAllBe(s => s.PlaceKey == ScenarioPlaces.Key(s.FeaturePath, s.Reading.Scenario, s.Reading.ExamplesOrdinal, s.Reading.RowOrdinal));
        placed.Scenarios.ShouldAllBe(s => s.PlaceKey.Length == 64 && s.PlaceKey == s.PlaceKey.ToLowerInvariant());
    }

    [Fact]
    public void TheSameRunWrittenWithAbsoluteWindowsPathsGetsTheSameKeys()
    {
        var content = CucumberFixtures.Read("reqnroll-passed-r282.ndjson");
        var absolute = content.Replace("\"uri\":\"Features/", "\"uri\":\"C:\\\\build\\\\fdw\\\\Features\\\\", StringComparison.Ordinal);
        absolute.ShouldNotBe(content);

        var relative = Placed(content, RepositoryRoot);
        var fromWindows = Placed(absolute, new FeaturePathRoots { RelativeTo = string.Empty, CheckoutRoot = @"C:\build\fdw" });

        fromWindows.Scenarios.Select(s => s.PlaceKey).ShouldBe(relative.Scenarios.Select(s => s.PlaceKey));
        fromWindows.Scenarios.Select(s => s.FeaturePath).ShouldBe(relative.Scenarios.Select(s => s.FeaturePath));
    }

    [Fact]
    public void TwoPathsThatAreOneFeatureFileInTheRepositoryRefuseTheRunAsOnePlace()
    {
        var reading = new RunReading
        {
            Implementation = "Reqnroll 3.3.4",
            ProtocolVersion = "30.1.0",
            FailedRunHooks = [],
            Scenarios = [Scenario("Features/Add.feature"), Scenario("./Features/Add.feature")],
        };

        var placed = ScenarioPlaces.Place(reading, "cucumber-messages", RepositoryRoot, NullLogger<AScenariosPlaceIsItsRepoRelativeFeatureFileHashedTests>.Instance);

        placed.IsFailure.ShouldBeTrue();
        Said(placed).ShouldContain("same place");
    }

    private static ScenarioRun Placed(string content, FeaturePathRoots roots)
    {
        var read = new CucumberMessagesResultFormat().Read(content, NullLogger.Instance);
        read.IsSuccess.ShouldBeTrue(Said(read));

        var placed = ScenarioPlaces.Place(read.ShouldHaveSucceeded(), "cucumber-messages", roots, NullLogger<AScenariosPlaceIsItsRepoRelativeFeatureFileHashedTests>.Instance);
        placed.IsSuccess.ShouldBeTrue(Said(placed));
        return placed.ShouldHaveSucceeded();
    }

    private static ScenarioReading Scenario(string featureUri) => new()
    {
        FeatureUri = featureUri,
        Scenario = "Add",
        Name = "Add",
        Tags = [],
        Outcome = ScenarioOutcomes.All().Single(outcome => outcome.Name == "Passed"),
        StepsWritten = 1,
    };

    private static string Sha(string place) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(place)));

    private static string Said<T>(Result<T> result) => string.Join(" | ", result.Messages.Select(m => m.Message));
}
