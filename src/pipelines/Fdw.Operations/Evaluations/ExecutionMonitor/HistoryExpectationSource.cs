using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// A run time computed from the pipeline's ended runs: the mean plus SigmaMultiplier sample standard deviations of the run times of the newest HistoryRunCount of them.
/// It states no RunWithinSeconds.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ExpectationSources), "History")]
public sealed class HistoryExpectationSource : ExpectationSourceBase
{
    /// <summary>Initializes a new instance of the <see cref="HistoryExpectationSource"/> class.</summary>
    public HistoryExpectationSource()
        : base("History", "A run time computed from the pipeline's newest ended runs: their mean plus SigmaMultiplier standard deviations.", readsHistory: true)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> Faults(ExecutionMonitorEvaluationConfiguration configuration)
    {
        var faults = new List<string>();
        if (configuration.HistoryRunCount is not >= 2)
        {
            faults.Add("a History source states a HistoryRunCount of at least 2");
        }

        if (configuration.MinimumRuns is not >= 2 || configuration.MinimumRuns > configuration.HistoryRunCount)
        {
            faults.Add("a History source states MinimumRuns of at least 2 and no more than HistoryRunCount");
        }

        if (configuration.SigmaMultiplier is not > 0)
        {
            faults.Add("a History source states a SigmaMultiplier above zero");
        }

        if (configuration.RunWithinSeconds is not null)
        {
            faults.Add("a History source states no RunWithinSeconds");
        }

        return faults;
    }

    /// <inheritdoc/>
    /// <remarks>Read with !: Faults refuses a History source that does not state it, on save and again when the factory builds the evaluator.</remarks>
    public override int RunsRead(ExecutionMonitorEvaluationConfiguration configuration) => configuration.HistoryRunCount!.Value;

    /// <inheritdoc/>
    public override int RunsNeeded(ExecutionMonitorEvaluationConfiguration configuration) => configuration.MinimumRuns!.Value;

    /// <inheritdoc/>
    public override TimeSpan? Expected(ExecutionMonitorEvaluationConfiguration configuration, IReadOnlyList<TimeSpan> runTimes)
    {
        var seconds = runTimes.Select(runTime => runTime.TotalSeconds).ToList();
        var mean = seconds.Average();
        var sigma = Math.Sqrt(seconds.Sum(value => (value - mean) * (value - mean)) / (seconds.Count - 1));
        return TimeSpan.FromSeconds(mean + (configuration.SigmaMultiplier!.Value * sigma));
    }
}
