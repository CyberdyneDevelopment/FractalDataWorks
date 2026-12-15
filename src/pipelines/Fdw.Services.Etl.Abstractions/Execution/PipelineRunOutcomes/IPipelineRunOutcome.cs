using Fdw.Collections;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>
/// How a pipeline run ends (FDW-9496): the code a run is closed with, the state its execution item ends in, and whether a PipelineRun evaluation may count it as a failure.
/// Every code a run is closed with is an option of <see cref="PipelineRunOutcomes"/>, never a string literal; a run whose pipeline could not be read closes with the read's own code.
/// </summary>
public interface IPipelineRunOutcome : ITypeOption<int, IPipelineRunOutcome>
{
    /// <summary>Gets whether a PipelineRun evaluation may state this outcome as one it counts as a failure.</summary>
    bool IsCounted { get; }

    /// <summary>Gets the state a run's execution item ends in when the run is closed with this outcome.</summary>
    IExecutionStateType ClosesIn { get; }

    /// <summary>Gets whether a run closed with this outcome succeeded.</summary>
    bool Succeeded { get; }
}
