using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A promotion of workspace items was refused: PromotionKindHasNoMover.
/// </summary>
/// <remarks>
/// HTTP 500, a fault of the host's registration: a kind that states <c>CanBePromoted</c> has no mover, or more than one, registered by the package that owns it (FDW-8982).
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionKindHasNoMover", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionKindHasNoMoverCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionKindHasNoMoverCode"/> class.</summary>
    public PromotionKindHasNoMoverCode()
        : base(90020, "PromotionKindHasNoMover",
            ResultSeverities.ByName("Error"),
            "The {kind} cannot be promoted on this host: {reason}",
            isRetryable: false)
    {
    }
}
