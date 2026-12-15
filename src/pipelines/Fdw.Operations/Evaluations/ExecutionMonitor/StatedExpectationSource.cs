using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>Limits the evaluation states: StartWithinSeconds, RunWithinSeconds or both, and none of the History members. It reads no runs.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ExpectationSources), "Stated")]
public sealed class StatedExpectationSource : ExpectationSourceBase
{
    /// <summary>Initializes a new instance of the <see cref="StatedExpectationSource"/> class.</summary>
    public StatedExpectationSource()
        : base("Stated", "Limits the evaluation states: StartWithinSeconds, RunWithinSeconds or both.", readsHistory: false)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> Faults(ExecutionMonitorEvaluationConfiguration configuration)
    {
        var faults = new List<string>();
        if (configuration.StartWithinSeconds is null && configuration.RunWithinSeconds is null)
        {
            faults.Add("a Stated source states StartWithinSeconds, RunWithinSeconds or both");
        }

        if (configuration.RunWithinSeconds is <= 0)
        {
            faults.Add("RunWithinSeconds is above zero");
        }

        if (configuration.HistoryRunCount is not null || configuration.SigmaMultiplier is not null || configuration.MinimumRuns is not null)
        {
            faults.Add("a Stated source states no HistoryRunCount, SigmaMultiplier or MinimumRuns");
        }

        return faults;
    }

    /// <inheritdoc/>
    public override int RunsRead(ExecutionMonitorEvaluationConfiguration configuration) => 0;

    /// <inheritdoc/>
    public override int RunsNeeded(ExecutionMonitorEvaluationConfiguration configuration) => 0;

    /// <inheritdoc/>
    public override TimeSpan? Expected(ExecutionMonitorEvaluationConfiguration configuration, IReadOnlyList<TimeSpan> runTimes)
        => configuration.RunWithinSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null;
}
