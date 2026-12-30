using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A promotion of workspace items was refused: PromotionItemNotOwned.
/// </summary>
/// <remarks>
/// HTTP 404. The source workspace holds no current <c>Owns</c> row for the item (FDW-8982).
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionItemNotOwned", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionItemNotOwnedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionItemNotOwnedCode"/> class.</summary>
    public PromotionItemNotOwnedCode()
        : base(30006, "PromotionItemNotOwned",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' does not own the {kind} '{id}'",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the promotion was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
