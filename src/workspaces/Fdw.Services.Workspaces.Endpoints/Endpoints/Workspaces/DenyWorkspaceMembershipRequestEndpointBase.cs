using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Declines a pending membership request — a named action, not a field change, so this is
/// a raw POST endpoint rather than a <c>CrudUpdateEndpointBase</c> derivative.</summary>
public abstract class DenyWorkspaceMembershipRequestEndpointBase : Endpoint<DenyWorkspaceMembershipRequestRequest, WorkspaceMembershipRequestDto>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly ILogger<DenyWorkspaceMembershipRequestEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="DenyWorkspaceMembershipRequestEndpointBase"/> class.</summary>
    protected DenyWorkspaceMembershipRequestEndpointBase(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IAuthenticationContextAccessor authContext,
        ILogger<DenyWorkspaceMembershipRequestEndpointBase>? logger = null)
    {
        _workspaces = workspaces;
        _access = access;
        _authContext = authContext;
        _logger = logger ?? NullLogger<DenyWorkspaceMembershipRequestEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/workspaces/{Name}/membership-requests/{RequestId}/deny");
        // Signed in is the only gate: MayManageMembers decides, and the owner, a member whose role
        // manages members, or a holder of workspaces:members each pass it (FDW-1071).
#if DEVELOP
        AllowAnonymous();
#endif
        Summary(s =>
        {
            s.Summary = "Decline a membership request";
            s.Description = "Marks the request Declined. No membership is granted.";
        });
        Tags("Workspaces");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(DenyWorkspaceMembershipRequestRequest req, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(req.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) { await SendError(workspace.PassUp(), ct).ConfigureAwait(false); return; }
        if (workspaceValue is null) { await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(WorkspacesAnswerLog<DenyWorkspaceMembershipRequestEndpointBase>.DenyWorkspaceMembershipRequestNotFound(_logger)), HttpContext)).ConfigureAwait(false); return; }

        var permitted = await _access.MayManageMembers(workspaceValue, ct).ConfigureAwait(false);
        if (permitted.IsCancelled) { await SendError(permitted, ct).ConfigureAwait(false); return; }
        if (WorkspaceAccessRefusals.Hides(permitted)) { await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(WorkspacesAnswerLog<DenyWorkspaceMembershipRequestEndpointBase>.DenyWorkspaceMembershipRequestNotFound2(_logger)), HttpContext)).ConfigureAwait(false); return; }
        if (permitted.IsFailure) { await SendError(permitted, ct).ConfigureAwait(false); return; }

        if (_authContext.Current is not { } caller || !Guid.TryParse(caller.UserId, out var reviewedByUserId))
        {
            await SendError(Failure.From(WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), _logger, ResultDetails.Create("name", req.Name, "reason", "the caller could not be resolved")), ct).ConfigureAwait(false);
            return;
        }

        var lookup = WorkspaceMembershipRequestLookup.FindPending(workspaceValue, _logger, req.Name, req.RequestId);
        if (!lookup.HasSucceeded(out var lookupValue)) { await SendError(lookup.PassUp(), ct).ConfigureAwait(false); return; }

        var found = lookupValue!;
        // Read before the save: names that cannot be read refuse the answer with nothing changed (FDW-10655).
        var names = await WorkspacePeople.OfRequests(
            [found], reviewedByUserId,
            Resolve<IUserConfigurationProvider>(), Resolve<IRoleConfigurationProvider>(), Resolve<IConfigurationGatewayProvider>(), ct).ConfigureAwait(false);
        if (!names.HasSucceeded(out var namesValue)) { await SendError(names.PassUp(), ct).ConfigureAwait(false); return; }

        found.Status = "Declined";
        found.ReviewedByUserId = reviewedByUserId;
        found.ReviewedAt = DateTimeOffset.UtcNow;
        found.ReviewNotes = req.ReviewNotes;

        // The request is a child of the workspace aggregate; found is the instance inside it.
        var saved = await _workspaces.Update(
            workspaceValue, workspaceValue.Domain, workspaceValue.Implementation, workspaceValue.Name, ct).ConfigureAwait(false);
        if (!saved.IsSuccess) { await SendError(saved, ct).ConfigureAwait(false); return; }

        await Send.OkAsync(WorkspaceMembershipRequestDtos.From(found, namesValue!), ct).ConfigureAwait(false);
    }

    private async Task SendError(Result result, CancellationToken ct)
    {
        var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(result, HttpContext);
        await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).WaitAsync(ct).ConfigureAwait(false);
    }
}
