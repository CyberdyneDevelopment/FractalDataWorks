using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results.Abstractions;

namespace Fdw.Results;

/// <summary>
/// Cancelled result status - the operation did not complete and did not fail (FDW-6060). Not a success, because there is no value to go on
/// with; not a failure, because nothing went wrong (FDW-6051: "Not a failure").
/// </summary>
/// <remarks>
/// Why not <c>CancelledStatus</c>: that name is the cancelled execution status in <c>Fdw.Results.ExecutionStatus</c>, and a type of the
/// same name one namespace up would be bound ahead of it wherever both namespaces are in scope.
/// </remarks>
[TypeOption(typeof(ResultStatuses), "Cancelled", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CancelledResultStatus : ResultStatusBase
{
    /// <summary>The status's Id; a result is cancelled when its status has this Id.</summary>
    public const int StatusId = 5;

    /// <summary>
    /// Initializes a new instance of the <see cref="CancelledResultStatus"/> class.
    /// </summary>
    public CancelledResultStatus()
        : base(
            id: StatusId,
            name: "Cancelled",
            isSuccess: false,
            isFailure: false,
            requiresAttention: false)
    {
    }
}
