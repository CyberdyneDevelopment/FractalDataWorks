using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A promotion of workspace items was refused: PromotionKindNotPromotable.
/// </summary>
/// <remarks>
/// HTTP 400. The resource kind of an item states <c>CanBePromoted</c> false (FDW-8982): a pipeline, a calculation or a data view stays with the project that built it.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionKindNotPromotable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionKindNotPromotableCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionKindNotPromotableCode"/> class.</summary>
    public PromotionKindNotPromotableCode()
        : base(20022, "PromotionKindNotPromotable",
            ResultSeverities.ByName("Error"),
            "The {kind} '{id}' cannot be promoted: that kind stays with the workspace that holds it",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the promotion was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
