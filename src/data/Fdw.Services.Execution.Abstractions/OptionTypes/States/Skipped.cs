using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Execution.Abstractions.OptionTypes.States;

/// <summary>
/// Final state of a process that was due and was not started: a scheduler skips a fire while a policy keeps its schedule paused (FDW-9493). Not an error: nothing ran, so nothing failed.
/// </summary>
[TypeOption(typeof(ProcessStates), "Skipped", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Skipped : ProcessStateBase
{
    /// <summary>
    /// Initializes a new instance of the Skipped state.
    /// </summary>
    public Skipped() : base("Skipped", isTerminal: true, isError: false, isActive: false, isInitial: false)
    {
    }

    /// <inheritdoc />
    public override IExecutionStateType ClosesWith => ExecutionStateTypes.Skipped;
}
