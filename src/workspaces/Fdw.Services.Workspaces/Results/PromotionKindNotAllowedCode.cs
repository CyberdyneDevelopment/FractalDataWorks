using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A promotion of workspace items was refused: PromotionKindNotAllowed.
/// </summary>
/// <remarks>
/// HTTP 400. The source workspace's kind does not hold development work, or the target's kind does not accept promotions or is not among the kinds the source's kind promotes into (FDW-8982). Both are read from the workspace kinds, never from their names.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionKindNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionKindNotAllowedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionKindNotAllowedCode"/> class.</summary>
    public PromotionKindNotAllowedCode()
        : base(20020, "PromotionKindNotAllowed",
            ResultSeverities.ByName("Error"),
            "Promotion from workspace '{name}' to workspace '{target}' refused: {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the promotion was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
