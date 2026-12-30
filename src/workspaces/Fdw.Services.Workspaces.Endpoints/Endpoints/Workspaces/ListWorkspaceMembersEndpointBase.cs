using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists a workspace's members.</summary>
/// <remarks>
/// Reads through the aggregate's composed Members collection, like <see cref="GetWorkspaceMapEndpointBase"/>
/// reads Resources/Relationships -- FDW-795's child-join fix already filters the child rows' own
/// IsCurrent/IsDeleted, so this is not the insert-only-cascade concern that keeps Attach/Create off
/// the aggregate's Save path.
/// </remarks>
public abstract class ListWorkspaceMembersEndpointBase
    : CrudListEndpointBase<WorkspaceNameRequest, WorkspaceMemberDto>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceMembersEndpointBase"/> class.</summary>
    protected ListWorkspaceMembersEndpointBase(
        ILogger<ListWorkspaceMembersEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _workspaces = workspaces;
        _access = access;
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>Who is in a workspace is part of viewing it: <see cref="IWorkspaceAccessPolicy.MayView"/> decides (FDW-936).</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/members";

    /// <inheritdoc />
    protected override string EndpointSummary => "List a workspace's members";

    /// <inheritdoc />
    protected override string EndpointDescription => "Returns everyone and every role holding membership in the workspace.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<WorkspaceMemberDto>>> LoadItems(
        WorkspaceNameRequest request, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<List<WorkspaceMemberDto>>();
        if (workspaceValue is null) return Result<List<WorkspaceMemberDto>>.Succeeded([]);

        var permitted = await _access.MayView(workspaceValue, ct).ConfigureAwait(false);
        if (permitted.IsCancelled)
            return permitted.PassUp<List<WorkspaceMemberDto>>();

        if (!permitted.IsSuccess)
        {
            // A hidden workspace answers as an absent one does here -- an empty list -- so its name
            // cannot be confirmed by probing; an undetermined decision is passed on.
            return WorkspaceAccessRefusals.Hides(permitted)
                ? Result<List<WorkspaceMemberDto>>.Succeeded([])
                : permitted.PassUp<List<WorkspaceMemberDto>>();
        }

        var members = workspaceValue.Members
            .Select(m => new WorkspaceMemberDto
            {
                Id = m.Id,
                SubjectType = m.SubjectType,
                SubjectId = m.SubjectId,
                MemberRole = m.MemberRole,
                State = m.State,
                JoinedAt = m.JoinedAt,
            })
            .ToList();

        return Result<List<WorkspaceMemberDto>>.Succeeded(members);
    }
}
