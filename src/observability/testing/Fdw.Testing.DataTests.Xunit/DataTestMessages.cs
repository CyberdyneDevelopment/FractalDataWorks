using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Cucumber.Messages;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Xunit;

/// <summary>The envelopes of one feature's run. A scenario that did not run has no test case, which a reader takes as no result.</summary>
internal static class DataTestMessages
{
    private const string Tool = "Fdw.Testing.DataTests.Xunit";

    public static IEnumerable<Envelope> Of(
        DataTestFeatureFile feature, DataTestDocument document, DataTestMessagesFeature recorded, TimeProvider clock)
    {
        var results = document.Pickles
            .Where(pickle => recorded.Results.ContainsKey(pickle.Pickle.Id))
            .Select(pickle => recorded.Results[pickle.Pickle.Id])
            .Where(result => result.Steps.Count > 0)
            .ToList();
        var steps = results.SelectMany(result => result.Steps).ToList();
        var now = clock.GetUtcNow();
        var started = steps.Count == 0 ? now : steps.Min(step => step.StartedAt);
        var finished = steps.Count == 0 ? now : steps.Max(step => step.StartedAt + step.Duration);

        yield return Envelope.Create(Meta());
        yield return Envelope.Create(new Source(feature.Uri, feature.Text, SourceMediaType.TEXT_X_CUCUMBER_GHERKIN_PLAIN));
        yield return Envelope.Create(document.GherkinDocument);
        foreach (var pickle in document.Pickles)
            yield return Envelope.Create(pickle.Pickle);
        yield return Envelope.Create(new TestRunStarted(Converters.ToTimestamp(started.UtcDateTime), recorded.RunId));
        foreach (var envelope in results.SelectMany(result => Case(result, recorded.RunId)))
            yield return envelope;
        yield return Envelope.Create(new TestRunFinished(
            null,
            results.All(result => result.Outcome.Id == ScenarioOutcomes.Passed.Id),
            Converters.ToTimestamp(finished.UtcDateTime),
            null,
            recorded.RunId));
    }

    private static IEnumerable<Envelope> Case(DataTestScenarioResult result, string runId)
    {
        // The reader numbers a file's pickles and steps from zero, so what is made here is told apart from them by its suffix.
        var caseId = result.Pickle.Pickle.Id + "-case";
        var attemptId = result.Pickle.Pickle.Id + "-attempt";
        yield return Envelope.Create(new TestCase(
            caseId,
            result.Pickle.Pickle.Id,
            [.. result.Steps.Select(step => new TestStep(null, step.Step.PickleStep.Id + "-test", step.Step.PickleStep.Id, [], []))],
            runId));
        yield return Envelope.Create(new TestCaseStarted(
            0, attemptId, caseId, null, Converters.ToTimestamp(result.Steps[0].StartedAt.UtcDateTime)));
        foreach (var step in result.Steps)
        {
            var testStepId = step.Step.PickleStep.Id + "-test";
            yield return Envelope.Create(new TestStepStarted(attemptId, testStepId, Converters.ToTimestamp(step.StartedAt.UtcDateTime)));
            yield return Envelope.Create(new TestStepFinished(
                attemptId,
                testStepId,
                new TestStepResult(
                    Converters.ToDuration(step.Duration), step.Reason,
                    DataTestStepStatuses.ByName(step.Outcome.Name).Status, null),
                Converters.ToTimestamp((step.StartedAt + step.Duration).UtcDateTime)));
        }

        var last = result.Steps[result.Steps.Count - 1];
        yield return Envelope.Create(new TestCaseFinished(
            attemptId, Converters.ToTimestamp((last.StartedAt + last.Duration).UtcDateTime), willBeRetried: false));
    }

    private static Meta Meta()
        => new(
            ProtocolVersion.Version,
            new Product(Tool, typeof(DataTestMessages).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion),
            new Product(".NET", Environment.Version.ToString()),
            new Product(RuntimeInformation.OSDescription, Environment.OSVersion.Version.ToString()),
            new Product(RuntimeInformation.ProcessArchitecture.ToString(), null),
            null);
}
