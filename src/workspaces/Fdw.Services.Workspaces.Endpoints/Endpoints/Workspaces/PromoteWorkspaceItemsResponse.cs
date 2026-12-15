using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>What a promotion recorded: one record for each item moved.</summary>
public class PromoteWorkspaceItemsResponse
{
    /// <summary>Gets or sets the records.</summary>
    public List<WorkspacePromotionDto> Promotions { get; set; } = [];
}
