using System.Text.Json.Nodes;
using Fdw.Results;
using Fdw.Testing.Results.Abstractions;
using Fdw.Testing.Results.ResultFormatOptions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Testing.Results.Tests;

/// <summary>
/// A run's result file in Cucumber Messages is read whole into each scenario's outcome (TC-1559; moved from TechCom's tests with the reader, FDW-9685): derived from its last attempt's step
/// results, hooks included, since the messages carry no status for a scenario; and a file that is cut off, does not parse, or cannot be
/// joined is refused saying why.
/// </summary>
/// <remarks>
/// The files are fixtures (<c>Fixtures/Cucumber</c>, whose README says where each comes from): two of Cucumber's own samples, and the first
/// real Reqnroll file, an ALL-SKIPPED run that proves only that its form is read, and the first real Reqnroll run with outcomes (r282, every
/// scenario passed, TC-1815). None counts toward an item. The cases the samples lack are
/// the samples changed a line at a time.
/// </remarks>
public sealed class AResultFileIsReadIntoEachScenariosOutcomeTests
{
    private static readonly (string Name, string Outcome)[] EveryStatus =
        [("Passing", "Passed"), ("Failing", "Failed"), ("Pending", "Pending"), ("Skipped", "Skipped"), ("Undefined", "Undefined"), ("Ambiguous", "Ambiguous")];

    private static readonly string[] HookOutcomes = ["Failed", "Failed", "Passed"];
    private static readonly string[] BeforeHookTags = ["@fail-before"];
    private static readonly (string Tag, int Scenarios)[] ReqnrollTags =
        [("@FDW-5663", 35), ("@FDW-5664", 21), ("@FDW-5666", 12), ("@FDW-5665", 2), ("@options-table-not-named", 1)];

    private static readonly (string Tag, int Scenarios)[] PassedRunTags = [("@FDW-7454", 55), ("@FDW-6340", 35), ("@P1", 55), ("@CoreFramework", 55)];

    private static readonly (string Scenario, string Name, int? Examples, int? Row)[] OutlineRows =
        [("Add <a>", "Add 1", 1, 1), ("Add <a>", "Add 2", 1, 2), ("Add <a>", "Add 3", 2, 1)];

    private const string SkipReason = "No host is named: set FDW_SCENARIO_HOST to run the data option route scenarios.";
    private const string SkipHook = "BEFORE_TEST_CASE hook Fdw.Services.Data.Scenarios.Tests.Fdw.Services.Data.Scenarios.Tests.Steps.ScenarioHooks.SkipWhenNoHostIsNamed";

    [Fact]
    public void EachScenarioOfTheAllStatusesSampleComesToTheOutcomeItsStepsSay()
    {
        var read = Read(Fixture("not-ours-all-statuses.ndjson"));

        read.IsSuccess.ShouldBeTrue(Said(read));
        read.ShouldHaveSucceeded().Scenarios.Select(s => (s.Name, s.Outcome.Name)).ShouldBe(EveryStatus);
        read.ShouldHaveSucceeded().Implementation.ShouldBe("fake-cucumber 123.45.6");
        read.ShouldHaveSucceeded().ProtocolVersion.ShouldBe("35.0.0");
        read.ShouldHaveSucceeded().FailedRunHooks.ShouldBeEmpty();

        var failing = read.ShouldHaveSucceeded().Scenarios.Single(s => s.Name == "Failing");
        failing.DecidingStep.ShouldBe("a failing step");
        failing.Message.ShouldBe("whoops");
        failing.StepsWritten.ShouldBe(3);

        var passing = read.ShouldHaveSucceeded().Scenarios.Single(s => s.Name == "Passing");
        passing.DecidingStep.ShouldBeNull();
        passing.Message.ShouldBeNull();
        read.ShouldHaveSucceeded().Scenarios.Single(s => s.Name == "Pending").DecidingStep.ShouldBe("a pending step");
    }

    [Fact]
    public void AFailingHookFailsItsScenarioAndAScenarioWhoseHooksPassPasses()
    {
        var read = Read(Fixture("not-ours-hooks-conditional.ndjson"));

        read.IsSuccess.ShouldBeTrue(Said(read));
        read.ShouldHaveSucceeded().Scenarios.Select(s => s.Outcome.Name).ShouldBe(HookOutcomes);

        var before = read.ShouldHaveSucceeded().Scenarios[0];
        before.DecidingStep.ShouldBe("BEFORE_TEST_CASE hook samples/hooks-conditional/hooks-conditional.ts:7");
        before.Message.ShouldBe("Exception in conditional hook");
        before.Tags.ShouldBe(BeforeHookTags);

        // A failing after hook fails a scenario whose step passed.
        read.ShouldHaveSucceeded().Scenarios[1].DecidingStep.ShouldBe("AFTER_TEST_CASE hook samples/hooks-conditional/hooks-conditional.ts:15");

        // Hook steps are no scenario steps.
        read.ShouldHaveSucceeded().Scenarios[2].StepsWritten.ShouldBe(1);
    }

    [Fact]
    public void ReqnrollsAllSkippedRunIsSkippedForEveryScenarioWithItsReasonAndWithoutXunitsMarker()
    {
        var read = Read(Fixture("reqnroll-all-skipped-r179.ndjson"));

        read.IsSuccess.ShouldBeTrue(Said(read));
        read.ShouldHaveSucceeded().Implementation.ShouldBe("Reqnroll 3.3.4");
        read.ShouldHaveSucceeded().ProtocolVersion.ShouldBe("30.1.0");

        var scenarios = read.ShouldHaveSucceeded().Scenarios;
        scenarios.Count.ShouldBe(35);

        // Each before hook passed nothing: it skipped, carrying the reason, and every step after it skipped. A passing after hook does not
        // make a skipped scenario a pass.
        scenarios.ShouldAllBe(s => s.Outcome.Name == "Skipped");
        scenarios.ShouldAllBe(s => s.DecidingStep == SkipHook);
        scenarios.ShouldAllBe(s => s.Message == SkipReason);

        // Each scenario's tags carry the feature's @FDW-5663 and its story's, each with its @.
        ReqnrollTags.ShouldAllBe(tag => scenarios.Count(s => s.Tags.Contains(tag.Tag)) == tag.Scenarios);

        // 305 steps ran in all: 35 before hooks, 35 after hooks and 235 scenario steps.
        scenarios.Sum(s => s.StepsWritten).ShouldBe(235);
        scenarios.Select(s => (s.FeatureUri, s.Scenario)).Distinct().Count().ShouldBe(35);
        scenarios.ShouldAllBe(s => s.ExamplesOrdinal == null && s.RowOrdinal == null);
    }

    [Fact]
    public void ReqnrollsFirstRunWithOutcomesIsReadIntoEveryScenarioPassedEachAtItsOwnPlace()
    {
        var read = Read(Fixture("reqnroll-passed-r282.ndjson"));

        read.IsSuccess.ShouldBeTrue(Said(read));
        read.ShouldHaveSucceeded().Implementation.ShouldBe("Reqnroll 3.3.4");
        read.ShouldHaveSucceeded().ProtocolVersion.ShouldBe("30.1.0");

        var scenarios = read.ShouldHaveSucceeded().Scenarios;
        scenarios.Count.ShouldBe(55);
        scenarios.ShouldAllBe(s => s.Outcome.Name == "Passed");

        // 55 scenarios but 33 names: five Outlines share one name across their 27 rows, and each row is its own place by its Examples table
        // and row (TC-1815, from TDD-development's reading of the file).
        scenarios.Select(s => s.Name).Distinct(StringComparer.Ordinal).Count().ShouldBe(33);
        scenarios.Count(s => s.ExamplesOrdinal != null && s.RowOrdinal != null).ShouldBe(27);
        scenarios.Select(s => (s.FeatureUri, s.Scenario, s.ExamplesOrdinal, s.RowOrdinal)).Distinct().Count().ShouldBe(55);
        scenarios.Select(s => s.FeatureUri).Distinct(StringComparer.Ordinal).Count().ShouldBe(4);

        // No hooks: every step written is a scenario step, and each passed.
        scenarios.Sum(s => s.StepsWritten).ShouldBe(168);

        // The feature's tags and the scenario's own, merged: two item keys, and @P1 and @CoreFramework that are keys of nothing.
        PassedRunTags.ShouldAllBe(tag => scenarios.Count(s => s.Tags.Contains(tag.Tag)) == tag.Scenarios);
    }

    [Fact]
    public void AReqnrollRunKeepsAFailedScenarioAndAnUndefinedOneApartWhereXunitCountsBothFailed()
    {
        var read = Read(Fixture("reqnroll-failed-undefined-r285-scratch.ndjson"));

        read.IsSuccess.ShouldBeTrue(Said(read));
        var scenarios = read.ShouldHaveSucceeded().Scenarios;
        scenarios.Count.ShouldBe(56);
        scenarios.Count(s => s.Outcome.Name == "Passed").ShouldBe(54);

        // A wrong expectation fails its scenario, with the assertion's own words; the step after it is skipped, which does not change the outcome.
        var failed = scenarios.Where(s => s.Outcome.Name == "Failed").ShouldHaveSingleItem();
        failed.Name.ShouldBe("Include puts the value in the list");
        failed.FeatureUri.ShouldBe("Features/SelectListOption.feature");
        failed.Message.ShouldNotBeNull().ShouldContain("should be");

        // A step nobody wrote is undefined, never failed: a feature can say "not written yet" apart from "failing" (TC-1819).
        var undefined = scenarios.Where(s => s.Outcome.Name == "Undefined").ShouldHaveSingleItem();
        undefined.Name.ShouldBe("A step nobody has written");
        undefined.FeatureUri.ShouldBe("Features/DataOptions.feature");

        scenarios.Sum(s => s.StepsWritten).ShouldBe(172);
    }

    [Fact]
    public void AFileCutOffBeforeItsRunFinishedIsRefused()
    {
        var read = Read(Without(Fixture("not-ours-all-statuses.ndjson"), line => line.ContainsKey("testRunFinished")));

        read.IsFailure.ShouldBeTrue();
        Said(read).ShouldContain("no testRunFinished");
    }

    [Fact]
    public void AScenarioWithAStepThatHasNoResultIsNoEvidence()
    {
        // The Passing scenario's attempt is 79; its first step's result is taken out.
        var lines = Lines(Fixture("not-ours-all-statuses.ndjson"));
        lines.Remove(lines.First(line => line["testStepFinished"]?["testCaseStartedId"]?.GetValue<string>() == "79"));

        var read = Read(Joined(lines));

        read.IsSuccess.ShouldBeTrue(Said(read));
        read.ShouldHaveSucceeded().Scenarios.Single(s => s.Name == "Passing").Outcome.Name.ShouldBe("NoEvidence");
        read.ShouldHaveSucceeded().Scenarios.Single(s => s.Name == "Failing").Outcome.Name.ShouldBe("Failed");
    }

    [Fact]
    public void AScenarioThatNeverStartedIsNoEvidence()
    {
        var read = Read(Without(Fixture("not-ours-all-statuses.ndjson"), line => line["testCaseStarted"]?["id"]?.GetValue<string>() == "79"));

        read.IsSuccess.ShouldBeTrue(Said(read));
        var passing = read.ShouldHaveSucceeded().Scenarios.Single(s => s.Name == "Passing");
        passing.Outcome.Name.ShouldBe("NoEvidence");
        passing.DecidingStep.ShouldBeNull();
    }

    [Fact]
    public void OnlyTheLastAttemptCounts()
    {
        // The Failing scenario (test case 59, attempt 80) says it will be retried, and a second attempt passes every step.
        var lines = Lines(Fixture("not-ours-all-statuses.ndjson"));
        lines.First(line => line["testCaseFinished"]?["testCaseStartedId"]?.GetValue<string>() == "80")!["testCaseFinished"]!["willBeRetried"] = true;
        var steps = lines.First(line => line["testCase"]?["id"]?.GetValue<string>() == "59")!["testCase"]!["testSteps"]!.AsArray()
            .Select(step => step!["id"]!.GetValue<string>()).ToList();
        var finished = lines.FindIndex(line => line.ContainsKey("testRunFinished"));
        lines.InsertRange(finished, [
            Line("""{"testCaseStarted":{"id":"900","testCaseId":"59","attempt":1,"timestamp":{"seconds":1,"nanos":0}}}"""),
            .. steps.Select(step => Line($$$$"""{"testStepFinished":{"testCaseStartedId":"900","testStepId":"{{{{step}}}}","testStepResult":{"status":"PASSED","duration":{"seconds":0,"nanos":1}},"timestamp":{"seconds":1,"nanos":1}}}""")),
            Line("""{"testCaseFinished":{"testCaseStartedId":"900","willBeRetried":false,"timestamp":{"seconds":1,"nanos":2}}}"""),
        ]);

        var read = Read(Joined(lines));

        read.IsSuccess.ShouldBeTrue(Said(read));
        read.ShouldHaveSucceeded().Scenarios.Single(s => s.Name == "Failing").Outcome.Name.ShouldBe("Passed");
    }

    [Fact]
    public void TwoScenariosAtTheSamePlaceRefuseTheFile()
    {
        var lines = Lines(Fixture("not-ours-all-statuses.ndjson"));
        var copy = JsonNode.Parse(lines.First(line => line["pickle"]?["name"]?.GetValue<string>() == "Passing").ToJsonString())!.AsObject();
        copy["pickle"]!["id"] = "a-second-passing";
        lines.Insert(lines.FindIndex(line => line.ContainsKey("testRunFinished")), copy);

        var read = Read(Joined(lines));

        read.IsFailure.ShouldBeTrue();
        Said(read).ShouldContain("same place");
    }

    [Fact]
    public void AFeatureFileThatDidNotParseRefusesTheFile()
    {
        var lines = Lines(Fixture("not-ours-all-statuses.ndjson"));
        lines.Insert(2, Line("""{"parseError":{"source":{"uri":"features/broken.feature"},"message":"(3:1): expected: #EOF, got 'Wat'"}}"""));

        var read = Read(Joined(lines));

        read.IsFailure.ShouldBeTrue();
        Said(read).ShouldContain("features/broken.feature did not parse");
    }

    [Fact]
    public void ALineThatIsNotJsonRefusesTheFileNamingTheLine()
    {
        var text = Fixture("not-ours-all-statuses.ndjson").Split('\n').ToList();
        text.Insert(2, "this is not json");

        var read = Read(string.Join('\n', text));

        read.IsFailure.ShouldBeTrue();
        Said(read).ShouldContain("Line 3");
    }

    [Fact]
    public void AStatusTheProtocolDoesNotDeclareRefusesTheFile()
    {
        var read = Read(Fixture("not-ours-all-statuses.ndjson").Replace("\"AMBIGUOUS\"", "\"MAYBE\"", StringComparison.Ordinal));

        read.IsFailure.ShouldBeTrue();
        Said(read).ShouldContain("MAYBE");
    }

    [Fact]
    public void AnOutlineRowIsPlacedByItsExamplesTableAndRow()
    {
        var read = Read(string.Join('\n',
            """{"meta":{"protocolVersion":"30.1.0","implementation":{"name":"Reqnroll","version":"3.3.4"}}}""",
            """{"gherkinDocument":{"uri":"Features/Add.feature","feature":{"name":"Add","children":[{"scenario":{"id":"s1","name":"Add <a>","examples":[{"tableBody":[{"id":"r1"},{"id":"r2"}]},{"tableBody":[{"id":"r3"}]}]}}]}}}""",
            """{"pickle":{"id":"p1","uri":"Features/Add.feature","name":"Add 1","astNodeIds":["s1","r1"],"tags":[],"steps":[]}}""",
            """{"pickle":{"id":"p2","uri":"Features/Add.feature","name":"Add 2","astNodeIds":["s1","r2"],"tags":[],"steps":[]}}""",
            """{"pickle":{"id":"p3","uri":"Features/Add.feature","name":"Add 3","astNodeIds":["s1","r3"],"tags":[],"steps":[]}}""",
            """{"testRunFinished":{"success":true}}"""));

        read.IsSuccess.ShouldBeTrue(Said(read));
        read.ShouldHaveSucceeded().Scenarios.Select(s => (s.Scenario, s.Name, s.ExamplesOrdinal, s.RowOrdinal)).ShouldBe(OutlineRows);

        // A test case that never ran is no evidence.
        read.ShouldHaveSucceeded().Scenarios.ShouldAllBe(s => s.Outcome.Name == "NoEvidence");
    }

    private static Result<RunReading> Read(string content) => new CucumberMessagesResultFormat().Read(content, NullLogger.Instance);

    private static List<JsonObject> Lines(string content)
        => [.. content.Split('\n').Where(line => !string.IsNullOrWhiteSpace(line)).Select(Line)];

    private static JsonObject Line(string line) => JsonNode.Parse(line)!.AsObject();

    private static string Joined(List<JsonObject> lines) => string.Join('\n', lines.Select(line => line.ToJsonString()));

    private static string Without(string content, Func<JsonObject, bool> left) => Joined([.. Lines(content).Where(line => !left(line))]);

    private static string Fixture(string name) => CucumberFixtures.Read(name);

    private static string Said<T>(Result<T> result) => string.Join(" | ", result.Messages.Select(m => m.Message));
}
