using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Workspaces.Promotions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Projects a recorded promotion onto its DTO, so the shape is defined once for every endpoint that returns one.</summary>
internal static class WorkspacePromotionDtos
{
    /// <summary>Projects one record.</summary>
    public static WorkspacePromotionDto From(WorkspacePromotionRecord record) => new()
    {
        Id = record.Id,
        Label = record.Label,
        FromWorkspaceId = record.FromWorkspaceId,
        ToWorkspaceId = record.ToWorkspaceId,
        ResourceType = record.ResourceType,
        ResourceId = record.ResourceId,
        PromotedByUserId = record.PromotedByUserId,
        PromotedAt = record.PromotedAt,
    };

    /// <summary>Projects a list of records.</summary>
    public static List<WorkspacePromotionDto> From(IEnumerable<WorkspacePromotionRecord> records) => [.. records.Select(From)];
}
