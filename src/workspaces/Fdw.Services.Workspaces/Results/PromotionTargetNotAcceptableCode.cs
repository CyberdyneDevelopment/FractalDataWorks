using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A promotion of workspace items was refused: PromotionTargetNotAcceptable.
/// </summary>
/// <remarks>
/// HTTP 400. The target is not Active, belongs to another tenant or another organization (document records and links are keyed per organization, so a promotion across organizations would leave documents behind), or is the source itself (FDW-8982).
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionTargetNotAcceptable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionTargetNotAcceptableCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionTargetNotAcceptableCode"/> class.</summary>
    public PromotionTargetNotAcceptableCode()
        : base(20021, "PromotionTargetNotAcceptable",
            ResultSeverities.ByName("Error"),
            "Workspace '{target}' cannot receive a promotion from workspace '{name}': {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the promotion was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
