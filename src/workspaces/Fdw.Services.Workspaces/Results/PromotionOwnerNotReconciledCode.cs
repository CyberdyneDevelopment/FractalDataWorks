using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A promotion of workspace items was refused: PromotionOwnerNotReconciled.
/// </summary>
/// <remarks>
/// HTTP 409. A data set holds the <c>Owns</c> row of the source but its stored owner is not that workspace (FDW-8982). It is listed and never fixed silently.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionOwnerNotReconciled", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionOwnerNotReconciledCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionOwnerNotReconciledCode"/> class.</summary>
    public PromotionOwnerNotReconciledCode()
        : base(41002, "PromotionOwnerNotReconciled",
            ResultSeverities.ByName("Error"),
            "The {kind} '{label}' is owned by workspace '{name}' but its stored owner is {owner}; it was not moved, and its owner must be reconciled first",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the promotion was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
