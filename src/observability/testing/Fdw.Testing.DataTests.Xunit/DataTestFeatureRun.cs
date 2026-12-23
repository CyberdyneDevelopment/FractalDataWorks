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
    private static readonly ILogger Log = NullLogger.Instance;

    /// <summary>Runs the scenario, or Examples row, at a line of a feature and records it for the run's Cucumber Messages.</summary>
    /// <param name="feature">The feature.</param>
    /// <param name="line">The line of the scenario or row.</param>
    /// <param name="cancellationToken">A token that stops the run.</param>
    /// <returns>Success when the scenario passed; otherwise the scenario, the step that stopped it and why.</returns>
    public static async Task<IGenericResult> Scenario(
        DataTestFeatureFile feature, int line, CancellationToken cancellationToken = default)
    {
        var read = Read(feature);
        if (read.IsFailure) return read;

        var pickle = At(read.Value!, line);
        if (pickle is null) return GenericResult.Failure(DataTestXunitLog.NoScenarioAtLine(Log, feature.Uri, line));

        var connection = DataTestConnections.Of(feature.Tests, Log);
        if (connection.IsFailure) return connection;

        var context = await connection.Value!.Open(cancellationToken).ConfigureAwait(false);
        if (context.IsFailure) return context;

        var ran = await DataTestScenarioRunner.Run(pickle, context.Value!, cancellationToken).ConfigureAwait(false);
        var recorded = DataTestMessagesFile.Record(feature, read.Value!, ran, context.Value!.Clock, Log);
        if (recorded.IsFailure) return recorded;
        if (ran.Outcome.Id == ScenarioOutcomes.Passed.Id) return GenericResult.Success();

        var stopped = ran.Steps.FirstOrDefault(step => step.Outcome.Id != ScenarioOutcomes.Passed.Id);
        return GenericResult.Failure(stopped is null
            ? DataTestXunitLog.ScenarioNotRun(Log, pickle.Name, ran.Outcome.Name)
            : DataTestXunitLog.ScenarioFailed(
                Log, pickle.Name, ran.Outcome.Name, stopped.Step.PickleStep.Text, feature.Uri, stopped.Step.Line,
                stopped.Reason ?? string.Empty));
    }

    internal static IGenericResult<DataTestDocument> Read(DataTestFeatureFile feature)
    {
        var vocabulary = DataTestVocabulary.FromKeywords(Log);
        return vocabulary.IsFailure
            ? vocabulary.ToNewResult<DataTestDocument>()
            : DataTestFeatureReader.Read(vocabulary.Value!, new DataTestSource(feature.Uri, feature.Text, feature.Language), Log);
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
