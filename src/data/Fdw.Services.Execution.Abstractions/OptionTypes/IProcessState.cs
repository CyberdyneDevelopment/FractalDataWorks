using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Collections;

namespace Fdw.Services.Execution.Abstractions.OptionTypes;

/// <summary>
/// Interface defining the contract for process state enum options.
/// </summary>
public interface IProcessState : ITypeOption<int, IProcessState>
{
    /// <summary>
    /// Gets whether this is a terminal state (no further transitions possible).
    /// </summary>
    bool IsTerminal { get; }

    /// <summary>
    /// Gets whether this state represents an error condition.
    /// </summary>
    bool IsError { get; }

    /// <summary>
    /// Gets whether this is the initial state for new processes.
    /// </summary>
    bool IsInitial { get; }

    /// <summary>
    /// Gets whether the process is actively running in this state.
    /// </summary>
    bool IsActive { get; }

    /// <summary>
    /// Gets the state an execution item is closed with when the work it recorded ended in this process state (FDW-9505): the work was finished, failed,
    /// cancelled, timed out or skipped, or it was handed on (created, pending or running elsewhere), and the item that handed it on has done its part.
    /// Each state declares it, so no caller matches a state's name to find it.
    /// </summary>
    IExecutionStateType ClosesWith { get; }
}