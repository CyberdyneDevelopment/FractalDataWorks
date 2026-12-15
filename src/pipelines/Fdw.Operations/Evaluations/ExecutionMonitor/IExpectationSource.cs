using System;
using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>An option of <see cref="ExpectationSources"/> (FDW-9502): which members of an ExecutionMonitor evaluation it reads, and the run time it expects from them.</summary>
public interface IExpectationSource : ITypeOption<int, IExpectationSource>
{
    /// <summary>Gets a value indicating whether the source reads the pipeline's ended runs.</summary>
    bool ReadsHistory { get; }

    /// <summary>What is wrong with an evaluation's members for this source: each a sentence, none when they fit.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <returns>The faults, empty when there is none.</returns>
    IReadOnlyList<string> Faults(ExecutionMonitorEvaluationConfiguration configuration);

    /// <summary>How many of the newest ended runs the source reads; zero for a source that reads none.</summary>
    /// <param name="configuration">The evaluation's configuration, whose members <see cref="Faults"/> finds fit.</param>
    /// <returns>The number of runs.</returns>
    int RunsRead(ExecutionMonitorEvaluationConfiguration configuration);

    /// <summary>How many ended runs the source needs before it states an expected run time; zero for a source that reads none.</summary>
    /// <param name="configuration">The evaluation's configuration, whose members <see cref="Faults"/> finds fit.</param>
    /// <returns>The number of runs.</returns>
    int RunsNeeded(ExecutionMonitorEvaluationConfiguration configuration);

    /// <summary>The run time the source expects.</summary>
    /// <param name="configuration">The evaluation's configuration, whose members <see cref="Faults"/> finds fit.</param>
    /// <param name="runTimes">The run times of the ended runs read, newest first; at least <see cref="RunsNeeded"/> of them.</param>
    /// <returns>The expected run time; none when the evaluation states no run limit.</returns>
    TimeSpan? Expected(ExecutionMonitorEvaluationConfiguration configuration, IReadOnlyList<TimeSpan> runTimes);
}
