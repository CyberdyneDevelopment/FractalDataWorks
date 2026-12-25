using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>
/// A run whose run identity could not be read, because a store or a service it reads did not answer, so it never ran. Unlike
/// <see cref="RunIdentityRefusedPipelineRunOutcome"/>, nothing refused the person: the failure's category is one a new try can pass, so a caller may try
/// the run again.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineRunOutcomes), "RunIdentityUnreadable")]
public sealed class RunIdentityUnreadablePipelineRunOutcome : PipelineRunOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="RunIdentityUnreadablePipelineRunOutcome"/> class.</summary>
    public RunIdentityUnreadablePipelineRunOutcome()
        : base("RunIdentityUnreadable", isCounted: false)
    {
    }

    /// <inheritdoc/>
    public override IExecutionStateType ClosesIn => ExecutionStateTypes.Failed;
}
