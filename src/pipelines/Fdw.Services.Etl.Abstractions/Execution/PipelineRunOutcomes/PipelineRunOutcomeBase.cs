using Fdw.Collections;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>Base class for the options of <see cref="PipelineRunOutcomes"/>, using the CRTP pattern.</summary>
public abstract class PipelineRunOutcomeBase : TypeOptionBase<PipelineRunOutcomeBase>, IPipelineRunOutcome
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunOutcomeBase"/> class.</summary>
    /// <param name="name">The option name, which is the code a run is closed with.</param>
    /// <param name="isCounted">Whether a PipelineRun evaluation may count the outcome as a failure.</param>
    protected PipelineRunOutcomeBase(string name, bool isCounted) : base(name, "PipelineRunOutcomes")
    {
        IsCounted = isCounted;
    }

    /// <inheritdoc/>
    public bool IsCounted { get; }

    /// <inheritdoc/>
    /// <remarks>Each option states its own: the generated NotFound sentinel can pass only null to a constructor parameter of a type option (TC009), as with ProcessStateBase.ClosesWith.</remarks>
    public abstract IExecutionStateType ClosesIn { get; }

    /// <inheritdoc/>
    public bool Succeeded => ClosesIn.IsSuccess;
}
