using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Execution.Abstractions.OptionTypes.States;

/// <summary>
/// Final state when a process has failed due to an error.
/// </summary>
[TypeOption(typeof(ProcessStates), "Failed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Failed : ProcessStateBase
{
    /// <summary>
    /// Initializes a new instance of the Failed state.
    /// </summary>
    public Failed() : base("Failed", isTerminal: true, isError: true, isActive: false, isInitial: false)
    {
    }

    /// <inheritdoc />
    public override IExecutionStateType ClosesWith => ExecutionStateTypes.Failed;
}