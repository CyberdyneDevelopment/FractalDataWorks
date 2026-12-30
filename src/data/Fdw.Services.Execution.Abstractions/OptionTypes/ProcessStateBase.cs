using Fdw.Collections;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Execution.Abstractions.OptionTypes;

/// <summary>
/// Base class for process states.
/// States represent the current condition of a process during its lifecycle.
/// Examples: Created, Running, Completed, Failed, Cancelled, etc.
/// </summary>
public abstract class ProcessStateBase : TypeOptionBase<IProcessState>, ITypeOption<int, ProcessStateBase>, IProcessState
{
    /// <summary>
    /// Initializes a new instance of the ProcessStateBase class.
    /// </summary>
    /// <param name="name">Name of the state.</param>
    /// <param name="isTerminal">Whether this is a terminal state.</param>
    /// <param name="isError">Whether this represents an error state.</param>
    /// <param name="isActive">Whether the process is actively running in this state.</param>
    /// <param name="isInitial">Whether this is the initial state for new processes.</param>
    protected ProcessStateBase(string name, bool isTerminal, bool isError, bool isActive, bool isInitial = false)
        : base(name)
    {
        IsTerminal = isTerminal;
        IsError = isError;
        IsActive = isActive;
        IsInitial = isInitial;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Abstract, so every state states its own (FDW-9505): a constructor parameter of the option's type could not be built by the collection's NotFound
    /// sentinel (TC009), and a name looked up by ByName would resolve a mistyped name to NotFound without a word.
    /// </remarks>
    public abstract IExecutionStateType ClosesWith { get; }

    /// <summary>
    /// Whether this is a terminal state (no further transitions possible).
    /// </summary>
    public bool IsTerminal { get; }

    /// <summary>
    /// Whether this state represents an error condition.
    /// </summary>
    public bool IsError { get; }

    /// <summary>
    /// Whether this is the initial state for new processes.
    /// </summary>
    public bool IsInitial { get; }

    /// <summary>
    /// Whether the process is actively running in this state.
    /// </summary>
    public bool IsActive { get; }
}