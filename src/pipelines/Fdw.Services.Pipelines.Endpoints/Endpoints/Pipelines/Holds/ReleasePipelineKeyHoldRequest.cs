using FastEndpoints;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>What a caller states to release the hold on a key (FDW-6939): the key in the query, so any text is carried exactly (FDW-8052). The tenant is the caller's.</summary>
public sealed class ReleasePipelineKeyHoldRequest
{
    /// <summary>Gets or sets the key, as the pipeline's template expands it.</summary>
    [QueryParam]
    public string Key { get; set; } = string.Empty;
}
