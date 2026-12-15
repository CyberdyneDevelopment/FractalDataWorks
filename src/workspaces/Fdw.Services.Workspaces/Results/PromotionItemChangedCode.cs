using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A promotion of workspace items was refused: PromotionItemChanged.
/// </summary>
/// <remarks>
/// HTTP 409. The <c>Owns</c> row an item was read with was not retired exactly once in the unit that writes (FDW-8982): a second promotion of the same item, or an archive in between, finds no row and never moves it twice.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionItemChanged", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionItemChangedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionItemChangedCode"/> class.</summary>
    public PromotionItemChangedCode()
        : base(41004, "PromotionItemChanged",
            ResultSeverities.ByName("Error"),
            "The {kind} '{label}' changed while it was promoted: workspace '{name}' held {rows} owning row(s) for it in the unit, not one; nothing was moved",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the promotion was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
