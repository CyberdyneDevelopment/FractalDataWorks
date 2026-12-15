using System;
using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>Base class for the options of <see cref="ExpectationSources"/> (FDW-9502), using the CRTP pattern.</summary>
public abstract class ExpectationSourceBase : TypeOptionBase<ExpectationSourceBase>, IExpectationSource
{
    /// <summary>Initializes a new instance of the <see cref="ExpectationSourceBase"/> class.</summary>
    /// <param name="name">The option name, as the evaluation's configuration states it.</param>
    /// <param name="description">The source, as the console shows it.</param>
    /// <param name="readsHistory">Whether the source reads the pipeline's ended runs.</param>
    protected ExpectationSourceBase(string name, string description, bool readsHistory)
        : base(name, name, description, "ExpectationSources")
    {
        ReadsHistory = readsHistory;
    }

    /// <inheritdoc/>
    public bool ReadsHistory { get; }

    /// <inheritdoc/>
    public abstract IReadOnlyList<string> Faults(ExecutionMonitorEvaluationConfiguration configuration);

    /// <inheritdoc/>
    public abstract int RunsRead(ExecutionMonitorEvaluationConfiguration configuration);

    /// <inheritdoc/>
    public abstract int RunsNeeded(ExecutionMonitorEvaluationConfiguration configuration);

    /// <inheritdoc/>
    public abstract TimeSpan? Expected(ExecutionMonitorEvaluationConfiguration configuration, IReadOnlyList<TimeSpan> runTimes);
}
