using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Fdw.Results;
using Fdw.Testing.Results.Abstractions;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;
using Fdw.Testing.Results.Logging;
using Fdw.Testing.Results.Reading.HookSourceOptions;
using Fdw.Testing.Results.Reading.MessageKindOptions;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.Results.Reading;

/// <summary>
/// Reads a run's result file in Cucumber Messages (NDJSON, one envelope a line) into each scenario's outcome (FDW-9685, moved from TechCom's
/// TC-1559 reader).
/// </summary>
/// <remarks>
/// <para>
/// The whole file is read, then joined: a step's result reaches its scenario through <c>testStepFinished.testCaseStartedId</c>, that
/// attempt's <c>testCaseId</c>, the test case's <c>pickleId</c>, and the step is one of that test case's <c>testSteps</c>.
/// </para>
/// <para>
/// A file is refused whole, saying why, when a line is not JSON, a feature file did not parse, it has no <c>testRunFinished</c> (the run was
/// cut off: <c>success</c> is not read as completeness, a run of only skipped steps being "successful"), it has no meta stating its formatter,
/// a step has a status the protocol does not declare, it refers to something it does not declare, a scenario has two test cases, or two
/// scenarios of one feature file are at the same place.
/// </para>
/// <para>
/// A scenario's outcome is derived, since the messages give none: the last attempt of its test case (one that will be retried is passed
/// over); every step result of that attempt, hook steps included; no evidence when it has no test case, never started, never finished, or
/// a step has no result; passed only when every step passed; otherwise the outcome of <see cref="ScenarioOutcomes"/> that comes first by its
/// <see cref="IScenarioOutcome.Precedence"/>.
/// </para>
/// </remarks>
internal static class CucumberMessagesReader
{
    // What xUnit puts before the reason of a skip decided while a test runs (Assert.Skip): the marker is xUnit's, and the reason is what
    // follows it.
    private const string XunitSkipMarker = "$XunitDynamicSkip$";

    /// <summary>Reads a result file.</summary>
    /// <param name="content">The file's text.</param>
    /// <param name="format">The format's words, for the log.</param>
    /// <param name="logger">The logger for the reader's messages.</param>
    /// <returns>What the file says, or a failure that says why it was refused.</returns>
    public static IGenericResult<RunReading> Read(string content, string format, ILogger logger)
    {
        var parsed = Parse(content, logger);
        if (parsed.IsFailure)
        {
            return parsed.ToNewResult<RunReading>();
        }

        var file = parsed.Value!;
        var writer = Writer(file, logger);
        if (writer.IsFailure)
        {
            return writer.ToNewResult<RunReading>();
        }

        var scenarios = Scenarios(file, logger);
        if (scenarios.IsFailure)
        {
            return scenarios.ToNewResult<RunReading>();
        }

        var hooks = FailedRunHooks(file, logger);
        if (hooks.IsFailure)
        {
            return hooks.ToNewResult<RunReading>();
        }

        TestResultsLog.FileRead(logger, file.Lines, format, writer.Value!.Implementation, writer.Value!.Protocol, scenarios.Value!.Count);
        return GenericResult<RunReading>.Success(new RunReading
        {
            Implementation = writer.Value!.Implementation, ProtocolVersion = writer.Value!.Protocol, Scenarios = scenarios.Value!, FailedRunHooks = hooks.Value!,
        });
    }

    // Every line read and indexed; a line that is not a JSON object refuses the file.
    private static IGenericResult<CucumberFile> Parse(string content, ILogger logger)
    {
        var file = new CucumberFile();
        var line = 0;
        foreach (var raw in content.Split('\n'))
        {
            line++;
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            JsonElement envelope;
            try
            {
                using var document = JsonDocument.Parse(raw);
                envelope = document.RootElement.Clone();
            }
            catch (JsonException ex)
            {
                return GenericResult<CucumberFile>.Failure(TestResultsLog.LineNotJson(logger, line, ex.Message));
            }

            if (envelope.ValueKind != JsonValueKind.Object)
            {
                return GenericResult<CucumberFile>.Failure(TestResultsLog.LineNotJson(logger, line, $"it is a {envelope.ValueKind}, not an object"));
            }

            Take(file, envelope);
            file.Lines++;
        }

        return GenericResult<CucumberFile>.Success(file);
    }

    // Each message of an envelope filed by its kind. A kind the join does not read (source, stepDefinition, testStepStarted...) is passed over.
    private static void Take(CucumberFile file, JsonElement envelope)
    {
        foreach (var message in envelope.EnumerateObject())
        {
            var kind = CucumberMessageKinds.ByWording(message.Name);
            if (!ReferenceEquals(kind, CucumberMessageKinds.NotFound))
            {
                kind.Take(file, message.Value);
            }
        }
    }

    // Who wrote the file, once it is known to be whole: every feature file parsed, the run finished, and a meta stating the formatter and the
    // protocol version.
    private static IGenericResult<RunWriter> Writer(CucumberFile file, ILogger logger)
    {
        if (file.ParseErrors.Count > 0)
        {
            return GenericResult<RunWriter>.Failure(TestResultsLog.FeatureNotParsed(logger, file.ParseErrors[0].Uri, file.ParseErrors[0].Error));
        }

        if (!file.RunFinished)
        {
            return GenericResult<RunWriter>.Failure(TestResultsLog.RunNotFinished(logger));
        }

        if (file.Meta is not { } meta || JsonText.Of(meta, "protocolVersion") is not { } protocol
            || !JsonText.Child(meta, "implementation", out var implementation) || JsonText.Of(implementation, "name") is not { } formatter)
        {
            return GenericResult<RunWriter>.Failure(TestResultsLog.MetaMissing(logger));
        }

        return GenericResult<RunWriter>.Success(new RunWriter(JsonText.Of(implementation, "version") is { } version ? $"{formatter} {version}" : formatter, protocol));
    }

    // Every scenario of the file, each at its own place in its feature file.
    private static IGenericResult<IReadOnlyList<ScenarioReading>> Scenarios(CucumberFile file, ILogger logger)
    {
        var places = new Dictionary<string, DocumentPlaces>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var scenarios = new List<ScenarioReading>();
        foreach (var pickle in file.Pickles)
        {
            var read = Scenario(file, pickle, places, logger);
            if (read.IsFailure)
            {
                return read.ToNewResult<IReadOnlyList<ScenarioReading>>();
            }

            if (!seen.Add($"{read.Value!.FeatureUri}\n{ScenarioPlaces.Words(read.Value!)}"))
            {
                return GenericResult<IReadOnlyList<ScenarioReading>>.Failure(TestResultsLog.ScenarioPlaceRepeated(logger, read.Value!.FeatureUri, ScenarioPlaces.Words(read.Value!)));
            }

            scenarios.Add(read.Value!);
        }

        return GenericResult<IReadOnlyList<ScenarioReading>>.Success(scenarios);
    }

    // One scenario: its place in its feature file, its tags, and what its last attempt came to.
    private static IGenericResult<ScenarioReading> Scenario(CucumberFile file, JsonElement pickle, Dictionary<string, DocumentPlaces> places, ILogger logger)
    {
        var placed = Place(file, pickle, places, logger);
        if (placed.IsFailure)
        {
            return placed.ToNewResult<ScenarioReading>();
        }

        var name = JsonText.Of(pickle, "name") ?? string.Empty;
        List<JsonElement> steps = pickle.TryGetProperty("steps", out var declared) && declared.ValueKind == JsonValueKind.Array ? [.. declared.EnumerateArray()] : [];
        var tested = Tested(file, placed.Value!, name, steps, logger);
        if (tested.IsFailure)
        {
            return tested.ToNewResult<ScenarioReading>();
        }

        return GenericResult<ScenarioReading>.Success(new ScenarioReading
        {
            FeatureUri = placed.Value!.Uri,
            Scenario = placed.Value!.Written,
            ExamplesOrdinal = placed.Value!.Examples,
            RowOrdinal = placed.Value!.Row,
            Name = name,
            Tags = Tags(pickle),
            Outcome = tested.Value!.Outcome,
            DecidingStep = tested.Value!.Step,
            Message = tested.Value!.Message,
            StepsWritten = steps.Count,
        });
    }

    // A scenario's tags, inherited ones included, each with its @.
    private static List<string> Tags(JsonElement pickle)
        => pickle.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array
            ? [.. tags.EnumerateArray().Select(tag => JsonText.Of(tag, "name")).OfType<string>()]
            : [];

    // Where a pickle's scenario stands: its feature file, its name as the file writes it, and for an Outline row its Examples table and row,
    // found by walking its node ids into that file's document.
    private static IGenericResult<Placed> Place(CucumberFile file, JsonElement pickle, Dictionary<string, DocumentPlaces> places, ILogger logger)
    {
        var id = JsonText.Of(pickle, "id") ?? string.Empty;
        if (JsonText.Of(pickle, "uri") is not { } uri)
        {
            return GenericResult<Placed>.Failure(TestResultsLog.NotDeclared(logger, "a feature file for the scenario", id));
        }

        if (!file.Documents.TryGetValue(uri, out var document))
        {
            return GenericResult<Placed>.Failure(TestResultsLog.NotDeclared(logger, "the feature file", uri));
        }

        if (!places.TryGetValue(uri, out var place))
        {
            place = DocumentPlaces.Of(document);
            places[uri] = place;
        }

        var nodes = JsonText.All(pickle, "astNodeIds");
        if (nodes.Count == 0 || !place.Scenarios.TryGetValue(nodes[0], out var written))
        {
            return GenericResult<Placed>.Failure(TestResultsLog.NotDeclared(logger, $"in {uri} the scenario", nodes.Count == 0 ? id : nodes[0]));
        }

        if (nodes.Count == 1)
        {
            return GenericResult<Placed>.Success(new Placed(id, uri, written, null, null));
        }

        return place.Rows.TryGetValue(nodes[1], out var row)
            ? GenericResult<Placed>.Success(new Placed(id, uri, written, row.Examples, row.Row))
            : GenericResult<Placed>.Failure(TestResultsLog.NotDeclared(logger, $"in {uri} the Examples row", nodes[1]));
    }

    // What a scenario's last attempt came to, the step that decided it and that step's message.
    private static IGenericResult<Came> Tested(CucumberFile file, Placed placed, string name, List<JsonElement> steps, ILogger logger)
    {
        if (!file.TestCases.TryGetValue(placed.Id, out var cases))
        {
            return GenericResult<Came>.Success(new Came(NoEvidence, null, null));
        }

        if (cases.Count > 1)
        {
            return GenericResult<Came>.Failure(TestResultsLog.TestCaseRepeated(logger, placed.Uri, name));
        }

        List<JsonElement> testSteps = cases[0].TryGetProperty("testSteps", out var declared) && declared.ValueKind == JsonValueKind.Array ? [.. declared.EnumerateArray()] : [];
        if (LastAttempt(file, cases[0]) is not { } attempt || testSteps.Count == 0)
        {
            return GenericResult<Came>.Success(new Came(NoEvidence, null, null));
        }

        var outcomes = StepOutcomes(file, JsonText.Of(attempt, "id") ?? string.Empty, testSteps, logger);
        if (outcomes.IsFailure)
        {
            return outcomes.ToNewResult<Came>();
        }

        // None of the steps came back: one has no result, so the file says nothing of how the scenario went.
        return outcomes.Value!.Count == 0 ? GenericResult<Came>.Success(new Came(NoEvidence, null, null)) : Decided(file, outcomes.Value!, steps, logger);
    }

    // The attempt that counts: the last that will not be retried, when it finished. None when it never started or never finished.
    private static JsonElement? LastAttempt(CucumberFile file, JsonElement testCase)
    {
        if (!file.Attempts.TryGetValue(JsonText.Of(testCase, "id") ?? string.Empty, out var attempts))
        {
            return null;
        }

        var last = attempts.Where(attempt => !WillBeRetried(file, attempt)).Select(attempt => (JsonElement?)attempt).MaxBy(attempt => AttemptOf(attempt!.Value));
        return last is { } counted && file.Finished.ContainsKey(JsonText.Of(counted, "id") ?? string.Empty) ? counted : null;
    }

    // Each step of the attempt with the outcome its result came to, hooks included; none at all when a step has no result.
    private static IGenericResult<List<StepCame>> StepOutcomes(CucumberFile file, string attemptId, List<JsonElement> testSteps, ILogger logger)
    {
        var outcomes = new List<StepCame>();
        foreach (var step in testSteps)
        {
            if (!file.StepResults.TryGetValue((attemptId, JsonText.Of(step, "id") ?? string.Empty), out var result))
            {
                return GenericResult<List<StepCame>>.Success([]);
            }

            var status = JsonText.Of(result, "status") ?? string.Empty;
            if (ScenarioOutcomes.All().FirstOrDefault(outcome => string.Equals(outcome.StepStatus, status, StringComparison.Ordinal)) is not { } came)
            {
                return GenericResult<List<StepCame>>.Failure(TestResultsLog.StatusNotDeclared(logger, status));
            }

            outcomes.Add(new StepCame(step, result, came));
        }

        return GenericResult<List<StepCame>>.Success(outcomes);
    }

    // Passed when every step passed; otherwise the outcome of the first step, by precedence, that did not, given with its message.
    private static IGenericResult<Came> Decided(CucumberFile file, List<StepCame> outcomes, List<JsonElement> steps, ILogger logger)
    {
        if (outcomes.All(step => string.Equals(step.Outcome.Name, Passed.Name, StringComparison.Ordinal)))
        {
            return GenericResult<Came>.Success(new Came(Passed, null, null));
        }

        // A step that did not pass came to an outcome with a precedence: only passed has a step status and none.
        var worst = outcomes.Where(step => step.Outcome.Precedence is not null).MinBy(step => step.Outcome.Precedence)!;
        var label = StepLabel(file, worst.Step, steps, logger);
        if (label.IsFailure)
        {
            return label.ToNewResult<Came>();
        }

        return GenericResult<Came>.Success(new Came(worst.Outcome, label.Value!, MessageOf(worst.Result)));
    }

    // Which attempt it is. Messages are written as proto3 JSON, which leaves a field holding its zero value out: an attempt with no number
    // is the first, attempt 0, as the protocol declares it.
    private static int AttemptOf(JsonElement attempt) => attempt.TryGetProperty("attempt", out var number) ? number.GetInt32() : 0;

    // Whether an attempt ended saying it will be run again: then a later attempt is the one that counts.
    private static bool WillBeRetried(CucumberFile file, JsonElement attempt)
        => file.Finished.TryGetValue(JsonText.Of(attempt, "id") ?? string.Empty, out var finished)
            && finished.TryGetProperty("willBeRetried", out var retried) && retried.ValueKind == JsonValueKind.True;

    // A step as a person reads it: a scenario step's text, or a hook labelled with its kind and its source.
    private static IGenericResult<string> StepLabel(CucumberFile file, JsonElement testStep, List<JsonElement> steps, ILogger logger)
    {
        if (JsonText.Of(testStep, "pickleStepId") is not { } pickleStep)
        {
            return HookLabel(file, JsonText.Of(testStep, "hookId") ?? string.Empty, logger);
        }

        return steps.FirstOrDefault(step => string.Equals(JsonText.Of(step, "id"), pickleStep, StringComparison.Ordinal)) is { ValueKind: JsonValueKind.Object } found
            ? GenericResult<string>.Success(JsonText.Of(found, "text") ?? string.Empty)
            : GenericResult<string>.Failure(TestResultsLog.NotDeclared(logger, "the scenario step", pickleStep));
    }

    // A hook labelled with its kind (BEFORE_TEST_CASE...) and its source, in the form its reference holds (HookSources). A hook the file does not
    // declare, or one whose reference holds none of the forms, refuses the file.
    private static IGenericResult<string> HookLabel(CucumberFile file, string hookId, ILogger logger)
    {
        if (!file.Hooks.TryGetValue(hookId, out var hook))
        {
            return GenericResult<string>.Failure(TestResultsLog.NotDeclared(logger, "the hook", hookId));
        }

        if (!JsonText.Child(hook, "sourceReference", out var reference)
            || HookSources.All().Select(form => form.Source(reference)).FirstOrDefault(source => source is not null) is not { } named)
        {
            return GenericResult<string>.Failure(TestResultsLog.NotDeclared(logger, "a source for the hook", hookId));
        }

        return GenericResult<string>.Success(JsonText.Of(hook, "type") is { } kind ? $"{kind} hook {named}" : $"hook {named}");
    }

    // A step result's message: the exception's message where the result carries an exception (protocol 22 and later), its message where it
    // carries none (the earlier form of the same thing), and xUnit's skip marker taken off.
    private static string? MessageOf(JsonElement result)
    {
        var message = JsonText.Child(result, "exception", out var exception) ? JsonText.Of(exception, "message") : JsonText.Of(result, "message");
        if (string.IsNullOrEmpty(message))
        {
            return null;
        }

        return message.StartsWith(XunitSkipMarker, StringComparison.Ordinal) ? message[XunitSkipMarker.Length..] : message;
    }

    // The run-level hooks that failed, each given with its reason.
    private static IGenericResult<IReadOnlyList<string>> FailedRunHooks(CucumberFile file, ILogger logger)
    {
        var failed = new List<string>();
        foreach (var (started, result) in file.RunHookResults)
        {
            if (!string.Equals(JsonText.Of(result, "status"), Failed.StepStatus, StringComparison.Ordinal))
            {
                continue;
            }

            if (!file.RunHookStarts.TryGetValue(started, out var hookId))
            {
                return GenericResult<IReadOnlyList<string>>.Failure(TestResultsLog.NotDeclared(logger, "the run hook start", started));
            }

            var label = HookLabel(file, hookId, logger);
            if (label.IsFailure)
            {
                return label.ToNewResult<IReadOnlyList<string>>();
            }

            failed.Add(MessageOf(result) is { } message ? $"{label.Value}: {message}" : label.Value!);
        }

        return GenericResult<IReadOnlyList<string>>.Success(failed);
    }

    // The outcome every step passing comes to, the one a scenario with no result comes to, and a failure, told by what each declares, never
    // by a name.
    private static IScenarioOutcome Passed => ScenarioOutcomes.All().Single(outcome => outcome.StepStatus is not null && outcome.Precedence is null);

    private static IScenarioOutcome NoEvidence => ScenarioOutcomes.All().Single(outcome => outcome.StepStatus is null);

    private static IScenarioOutcome Failed => ScenarioOutcomes.All().Single(outcome => outcome.Precedence == 1);

    private sealed record RunWriter(string Implementation, string Protocol);

    private sealed record Placed(string Id, string Uri, string Written, int? Examples, int? Row);

    private sealed record StepCame(JsonElement Step, JsonElement Result, IScenarioOutcome Outcome);

    private sealed record Came(IScenarioOutcome Outcome, string? Step, string? Message);
}
