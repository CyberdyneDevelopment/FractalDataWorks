using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

/// <summary>
/// Running - execution is actively in progress.
/// </summary>
[TypeOption(typeof(ExecutionStateTypes), "Running", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class RunningStateType : ExecutionStateTypeBase
{
    private static readonly string[] ValidTransitionsArray = new[] { "Completed", "Failed", "Paused", "Retrying", "Compensating", "Cancelled", "Interrupted", "TimedOut", "Skipped" };

    /// <summary>
    /// Initializes a new instance of the <see cref="RunningStateType"/> class.
    /// </summary>
    public RunningStateType()
        : base(
            name: "Running",
            displayName: "Running",
            isTerminal: false,
            isSuccess: false,
            isFailure: false,
            isExecuting: true,
            canTriggerEscalation: true,
            validTransitions: ValidTransitionsArray)
    {
    }
}