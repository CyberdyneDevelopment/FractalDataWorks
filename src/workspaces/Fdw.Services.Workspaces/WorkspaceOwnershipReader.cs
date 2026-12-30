using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Reads who a workspace belongs to: its tenant, and the organization that names it as its default (FDW-1101, FDW-3668).
/// </summary>
/// <remarks>
/// A workspace name is unique within a tenant only, so a caller who sees several tenants needs the tenant to tell
/// same-named workspaces apart. The workspace's own organization is read through <see cref="IOrganizationConfigurationProvider"/>, and the
/// workspace is that organization's default workspace when its <c>DefaultWorkspaceId</c> names this workspace. A workspace always
/// has an organization; one that names none is a failure, never a workspace under its tenant.
/// </remarks>
public static class WorkspaceOwnershipReader
{
    /// <summary>Reads the ownership of <paramref name="workspace"/>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="organizations">Reads the workspace's organization.</param>
    /// <param name="workspace">The workspace.</param>
    /// <param name="logger">The logger that records the read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ownership; a failure when the workspace carries no tenant or no organization, or its organization could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<WorkspaceOwnership>> Read<TOwner>(
        IOrganizationConfigurationProvider organizations,
        IWorkspaceImplementationConfiguration workspace,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        if (workspace.TenantId is not { } tenantId)
            return Failure.From(WorkspaceOwnershipLog<TOwner>.NoOwningTenant(logger, workspace.Name));

        if (workspace.OrganizationId == Guid.Empty)
            return Failure.From(WorkspaceOwnershipLog<TOwner>.NoOwningOrganization(logger, workspace.Name));

        var organization = (await organizations.Get(workspace.OrganizationId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(PlaceAncestryLog<TOwner>.OrganizationNotFound(logger, workspace.OrganizationId.ToString("D", CultureInfo.InvariantCulture))));
        if (!organization.HasSucceeded(out var organizationValue)) return organization.PassUp<WorkspaceOwnership>();

        var defaultFor = organizationValue!.DefaultWorkspaceId == workspace.Id ? organizationValue : null;
        WorkspaceOwnershipLog<TOwner>.OwnershipRead(logger, workspace.Name, tenantId.ToString("D", CultureInfo.InvariantCulture), defaultFor is not null);
        return Result<WorkspaceOwnership>.Succeeded(new WorkspaceOwnership(tenantId, defaultFor));
    }
}
