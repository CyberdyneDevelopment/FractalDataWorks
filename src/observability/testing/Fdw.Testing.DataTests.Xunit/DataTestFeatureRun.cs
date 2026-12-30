using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Xunit.Logging;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;
using Io.Cucumber.Messages.Types;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Testing.DataTests.Xunit;

/// <summary>What a generated test calls (FDW-9694).</summary>
public static class DataTestFeatureRun
{
    private static readonly ILogger<DataTestFeatureFile> Log = NullLogger<DataTestFeatureFile>.Instance;

    /// <summary>Runs the scenario, or Examples row, at a line of a feature and records it for the run's Cucumber Messages.</summary>
    /// <param name="feature">The feature.</param>
    /// <param name="line">The line of the scenario or row.</param>
    /// <param name="cancellationToken">A token that stops the run.</param>
    /// <returns>Success when the scenario passed; otherwise the scenario, the step that stopped it and why.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Scenario(
        DataTestFeatureFile feature, int line, CancellationToken cancellationToken = default)
    {
        var read = Read(feature);
        if (!read.HasSucceeded(out var readValue)) return read.PassUp();

        var pickle = At(readValue!, line);
        if (pickle is null) return Failure.From(DataTestXunitLog<DataTestFeatureFile>.NoScenarioAtLine(Log, feature.Uri, line));

        var connection = DataTestConnections.Of(feature.Tests, Log);
        if (!connection.HasSucceeded(out var connectionValue)) return connection.PassUp();

        var context = await connectionValue!.Open(cancellationToken).ConfigureAwait(false);
        if (!context.HasSucceeded(out var contextValue)) return context.PassUp();

        var ran = await DataTestScenarioRunner.Run(pickle, contextValue!, cancellationToken).ConfigureAwait(false);
        var recorded = DataTestMessagesFile.Record(feature, readValue!, ran, contextValue!.Clock, Log);
        if (!recorded.IsSuccess) return recorded;
        if (ran.Outcome.Id == ScenarioOutcomes.Passed.Id) return Result.Succeeded();

        var stopped = ran.Steps.FirstOrDefault(step => step.Outcome.Id != ScenarioOutcomes.Passed.Id);
        return Failure.From(stopped is null
            ? DataTestXunitLog<DataTestFeatureFile>.ScenarioNotRun(Log, pickle.Name, ran.Outcome.Name)
            : DataTestXunitLog<DataTestFeatureFile>.ScenarioFailed(
                Log, pickle.Name, ran.Outcome.Name, stopped.Step.PickleStep.Text, feature.Uri, stopped.Step.Line,
                stopped.Reason ?? string.Empty));
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<DataTestDocument> Read(DataTestFeatureFile feature)
    {
        var vocabulary = DataTestVocabulary.FromKeywords(Log);
        return !vocabulary.HasSucceeded(out var vocabularyValue) || vocabularyValue is not { } keywords
            ? vocabulary.PassUp<DataTestDocument>()
            : DataTestFeatureReader.Read(keywords, new DataTestSource(feature.Uri, feature.Text, feature.Language), Log);
    }

    // A pickle's last AST node is its Examples row, or its scenario when it has none.
    private static DataTestPickle? At(DataTestDocument document, int line)
    {
        var lines = new Dictionary<string, long>(StringComparer.Ordinal);
        var feature = document.GherkinDocument.Feature!;
        foreach (var scenario in feature.Children.Select(child => child.Scenario)
                     .Concat(feature.Children.SelectMany(child => child.Rule?.Children ?? []).Select(child => child.Scenario))
                     .OfType<Scenario>())
        {
            lines[scenario.Id] = scenario.Location.Line;
            foreach (var row in scenario.Examples.SelectMany(examples => examples.TableBody))
                lines[row.Id] = row.Location.Line;
        }

        return document.Pickles.FirstOrDefault(
            pickle => lines.TryGetValue(pickle.Pickle.AstNodeIds[pickle.Pickle.AstNodeIds.Count - 1], out var at) && at == line);
    }
}
