using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>What a workspace received by promotion and what it handed on, newest first.</summary>
public class WorkspacePromotionsResponse
{
    /// <summary>Gets or sets the items that moved into the workspace.</summary>
    public List<WorkspacePromotionDto> Arrived { get; set; } = [];

    /// <summary>Gets or sets the items that left the workspace.</summary>
    public List<WorkspacePromotionDto> Left { get; set; } = [];
}
