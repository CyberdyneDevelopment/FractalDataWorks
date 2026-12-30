using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists a workspace's membership requests.</summary>
/// <remarks>
/// WorkspaceMembershipRequestConfiguration is not composed onto the aggregate (unlike
/// Members/Resources/Relationships), so this reads directly through the gateway, the same shape as
/// the write-side endpoints in this file group.
/// </remarks>
public abstract class ListWorkspaceMembershipRequestsEndpointBase
    : CrudListEndpointBase<WorkspaceNameRequest, WorkspaceMembershipRequestDto>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceMembershipRequestsEndpointBase"/> class.</summary>
    protected ListWorkspaceMembershipRequestsEndpointBase(
        ILogger<ListWorkspaceMembershipRequestsEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _workspaces = workspaces;
        _access = access;
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>The requests are for the people who decide them, so <see cref="IWorkspaceAccessPolicy.MayManageMembers"/> decides -- the same test approving or denying one applies (FDW-1071). Viewing is not enough: an Open workspace is viewable by everyone in the tenant, and who asked to join is not theirs to read (FDW-936).</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/membership-requests";

    /// <inheritdoc />
    protected override string EndpointSummary => "List a workspace's membership requests";

    /// <inheritdoc />
    protected override string EndpointDescription => "Returns every request to join the workspace, reviewed or not.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<WorkspaceMembershipRequestDto>>> LoadItems(
        WorkspaceNameRequest request, CancellationToken ct)
    {
        // One level down: the requests and the members the access policy reads, not the workspace's
        // resources, relationships or notes (FDW-951).
        var workspace = await _workspaces.Get(request.Name, ConfigurationLevels.Children, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<List<WorkspaceMembershipRequestDto>>();
        if (workspaceValue is null) return Result<List<WorkspaceMembershipRequestDto>>.Succeeded([]);

        var permitted = await _access.MayManageMembers(workspaceValue, ct).ConfigureAwait(false);
        if (permitted.IsCancelled)
            return permitted.PassUp<List<WorkspaceMembershipRequestDto>>();

        if (!permitted.IsSuccess)
        {
            // A hidden workspace answers as an absent one does here -- an empty list -- so its name
            // cannot be confirmed by probing; one they may view but not change answers 403.
            return WorkspaceAccessRefusals.Hides(permitted)
                ? Result<List<WorkspaceMembershipRequestDto>>.Succeeded([])
                : permitted.PassUp<List<WorkspaceMembershipRequestDto>>();
        }

        // The requests are children of the workspace aggregate, composed by the same read.
        var names = await WorkspacePeople.OfRequests(
            [.. workspaceValue.MembershipRequests], null,
            Resolve<IUserConfigurationProvider>(), Resolve<IRoleConfigurationProvider>(), Resolve<IConfigurationGatewayProvider>(), ct).ConfigureAwait(false);
        return names.HasSucceeded(out var namesValue)
            ? Result<List<WorkspaceMembershipRequestDto>>.Succeeded(
                [.. workspaceValue.MembershipRequests.Select(stored => WorkspaceMembershipRequestDtos.From(stored, namesValue!))])
            : names.PassUp<List<WorkspaceMembershipRequestDto>>();
    }
}
