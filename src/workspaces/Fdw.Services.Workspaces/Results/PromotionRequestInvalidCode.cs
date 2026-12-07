using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A promotion of workspace items was refused: PromotionRequestInvalid.
/// </summary>
/// <remarks>
/// HTTP 400. The request names no target, no item, or the same item twice (FDW-8982).
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionRequestInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionRequestInvalidCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionRequestInvalidCode"/> class.</summary>
    public PromotionRequestInvalidCode()
        : base(20023, "PromotionRequestInvalid",
            ResultSeverities.ByName("Error"),
            "Promotion from workspace '{name}' refused: {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the promotion was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
