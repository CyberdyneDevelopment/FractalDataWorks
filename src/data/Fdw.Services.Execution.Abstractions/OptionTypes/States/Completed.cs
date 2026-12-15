using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Execution.Abstractions.OptionTypes.States;

/// <summary>
/// Final state when a process has completed successfully.
/// </summary>
[TypeOption(typeof(ProcessStates), "Completed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Completed : ProcessStateBase
{
    /// <summary>
    /// Initializes a new instance of the Completed state.
    /// </summary>
    public Completed() : base("Completed", isTerminal: true, isError: false, isActive: false, isInitial: false)
    {
    }

    /// <inheritdoc />
    public override IExecutionStateType ClosesWith => ExecutionStateTypes.Completed;
}