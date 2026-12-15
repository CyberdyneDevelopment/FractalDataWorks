using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Results;

/// <summary>The promotion record of a thing leads back to a workspace it already passed through (FDW-8984).</summary>
/// <remarks>
/// A fault in stored data, not in the request: a thing is promoted out of a workspace that holds development work into one that accepts it, and the second
/// kind never promotes on, so a record that returns to a workspace was written wrongly. The read stops and says so rather than leave the loop out of the
/// answer. HTTP 500.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionHistoryCycle", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionHistoryCycleCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionHistoryCycleCode"/> class.</summary>
    public PromotionHistoryCycleCode()
        : base(90025, "PromotionHistoryCycle",
            ResultSeverities.ByName("Error"),
            "The promotion record of {kind} '{id}' returns to workspace '{workspace}', which it already passed through",
            isRetryable: false)
    {
    }
}
