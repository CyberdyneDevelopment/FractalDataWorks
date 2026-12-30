using System;
using System.Linq;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Projects templates and the roles a request states onto the shapes on either side.</summary>
internal static class WorkspaceTemplateMapper
{
    /// <summary>Projects a template onto its wire shape.</summary>
    /// <param name="template">The template.</param>
    /// <param name="tenantId">The caller's tenant.</param>
    /// <returns>The wire shape.</returns>
    internal static WorkspaceTemplateDto From(IWorkspaceTemplateImplementationConfiguration template, Guid tenantId) => new()
    {
        Id = template.Id,
        Name = template.Name,
        SingularName = template.SingularName,
        PluralName = template.PluralName,
        IsOwn = template.TenantId == tenantId,
        IsOffered = template.IsOffered,
        IsDefault = template.IsDefault,
        HoldsDevelopmentWork = template.HoldsDevelopmentWork,
        AcceptsPromotions = template.AcceptsPromotions,
        ItemTypes = [.. template.ItemTypes.Select(itemType => itemType.Name).OrderBy(name => name, StringComparer.Ordinal)],
        Roles = [.. template.Roles.OrderByDescending(role => role.Rank).Select(role => new WorkspaceRoleDto
        {
            Name = role.Name,
            Rank = role.Rank,
            MayChangeWorkspace = role.MayChangeWorkspace,
            MayManageMembers = role.MayManageMembers,
            Rights = [.. template.RoleRights.Where(right => string.Equals(right.RoleName, role.Name, StringComparison.Ordinal)).Select(right => new WorkspaceRoleRightDto
            {
                ItemType = right.ItemType,
                MayView = right.MayView,
                MayRead = right.MayRead,
                MayAdd = right.MayAdd,
                MayManage = right.MayManage,
            })],
        })],
    };

    /// <summary>Reads a template from a request.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The template as stated.</returns>
    internal static StatedTemplate Stated(SaveWorkspaceTemplateRequest request) => new(
        request.Name, request.SingularName, request.PluralName, request.IsOffered, request.IsDefault, request.HoldsDevelopmentWork, request.AcceptsPromotions,
        [.. request.ItemTypes],
        [.. request.Roles.Select(role => new StatedRole(role.Name, role.Rank, role.MayChangeWorkspace, role.MayManageMembers, [.. role.Rights.Select(Stated)]))]);

    /// <summary>Reads one right of a role from a request.</summary>
    /// <param name="right">The right.</param>
    /// <returns>The right as stated.</returns>
    internal static StatedRoleRight Stated(WorkspaceRoleRightDto right)
        => new(right.ItemType, new WorkspaceItemRights(right.MayView, right.MayRead, right.MayAdd, right.MayManage));
}
