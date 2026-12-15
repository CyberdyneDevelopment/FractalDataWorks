using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

/// <summary>
/// Skipped - the execution did not do its work, and nothing failed (FDW-9505): a schedule's fire that found the schedule held by a policy (FDW-9493).
/// </summary>
/// <remarks>Terminal, neither a success nor a failure, and it raises no escalation, as a pause a person or a policy chose is no fault.</remarks>
[TypeOption(typeof(ExecutionStateTypes), "Skipped", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SkippedStateType : ExecutionStateTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SkippedStateType"/> class.
    /// </summary>
    public SkippedStateType()
        : base(
            name: "Skipped",
            displayName: "Skipped",
            isTerminal: true,
            isSuccess: false,
            isFailure: false,
            isExecuting: false,
            canTriggerEscalation: false,
            validTransitions: System.Array.Empty<string>())
    {
    }
}