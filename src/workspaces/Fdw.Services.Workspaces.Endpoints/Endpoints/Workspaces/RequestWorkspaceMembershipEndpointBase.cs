using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Asks to join a workspace, for the caller — honours the workspace's own <see cref="IWorkspaceImplementationConfiguration.JoinPolicy"/>.</summary>
/// <remarks>
/// The request is always for the caller, as a User (FDW-1070): naming another subject is member
/// management, which this endpoint never does. An AutoApprove workspace grants the role it states in
/// <see cref="IWorkspaceImplementationConfiguration.AutoApproveRole"/>, never the role asked for, so
/// whoever can find the workspace cannot make themselves its Owner.
/// <para>
/// Requesting is the thing someone without write access does, so this never calls MayWrite. It asks
/// <see cref="IWorkspaceAccessPolicy.MaySee"/> instead: you can ask to join only a workspace you can
/// find, and a Private one you cannot see answers as if it did not exist, so its name cannot be
/// confirmed by requesting to join it (FDW-936). A Closed policy is a business refusal read off the
/// workspace's own configuration, not an authorization decision.
/// </para>
/// </remarks>
public abstract class RequestWorkspaceMembershipEndpointBase
    : CrudCreateEndpointBase<RequestWorkspaceMembershipRequest, WorkspaceMembershipRequestDto>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IWorkspaceAccessPolicy _access;

    // Set by CheckExists when it finds a conflict, read back by DuplicateMessage.
    private WorkspaceMembershipRequestConfiguration? _conflict;

    /// <summary>Initializes a new instance of the <see cref="RequestWorkspaceMembershipEndpointBase"/> class.</summary>
    protected RequestWorkspaceMembershipEndpointBase(
        ILogger<RequestWorkspaceMembershipEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        IAuthenticationContextAccessor authContext,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _workspaces = workspaces;
        _authContext = authContext;
        _access = access;
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>Anyone signed in may ask to join a workspace they can see; <see cref="IWorkspaceAccessPolicy.MaySee"/> decides (FDW-936).</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/membership-requests";

    /// <inheritdoc />
    protected override string EndpointSummary => "Ask to join a workspace";

    /// <inheritdoc />
    protected override string EndpointDescription => "Requests membership, honouring the workspace's join policy.";

    /// <inheritdoc />
    protected override string GetResourceName(RequestWorkspaceMembershipRequest request) => request.Name;

    /// <inheritdoc />
    /// <remarks>
    /// A caller with an already-Pending request cannot ask again until it is reviewed. Asked only of a
    /// workspace the caller may see: a 409 for one they may not would confirm its name (FDW-1079).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(RequestWorkspaceMembershipRequest request, CancellationToken ct)
    {
        if (CallerUserId() is not { } callerUserId) return Result<bool>.Succeeded(false);

        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<bool>();
        if (workspaceValue is null) return Result<bool>.Succeeded(false);

        var sees = await _access.MaySee(workspaceValue, ct).ConfigureAwait(false);
        // A refusal reads as no; an undetermined answer or a cancel passes up whole (FDW-6830).
        if (WorkspaceAccessRefusals.IsRefusal(sees)) return Result<bool>.Succeeded(false);
        if (!sees.IsSuccess) return sees.PassUp<bool>();

        // The workspace's requests are composed with it, current versions only.
        _conflict = workspaceValue.MembershipRequests.FirstOrDefault(r =>
            ReferenceEquals(WorkspaceSubjectTypes.ByName(r.SubjectType), WorkspaceSubjectTypes.User)
            && r.SubjectId == callerUserId
            && string.Equals(r.Status, "Pending", StringComparison.Ordinal));
        return Result<bool>.Succeeded(_conflict is not null);
    }

    // The caller as a User subject, or null when there is no caller or its UserId is not a Guid.
    private Guid? CallerUserId()
        => _authContext.Current is { } caller && Guid.TryParse(caller.UserId, out var userId) ? userId : null;

    /// <inheritdoc />
    protected override string DuplicateMessage(RequestWorkspaceMembershipRequest request) =>
        _conflict is null
            ? base.DuplicateMessage(request)
            : $"{_conflict.SubjectType} '{_conflict.SubjectId}' already has a pending request on '{request.Name}'";

    // The role asked for must be one of the workspace's. Asked once the caller is known to see the workspace, so its roles are told to nobody else.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result RoleAskedFor(IWorkspaceImplementationConfiguration workspace, string requestedRole)
        => WorkspaceRoles.IsKnown(WorkspaceRoles.ByName(workspace, requestedRole))
            ? Result.Succeeded()
            : Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLifecycleValueInvalid"), Logger,
                ResultDetails.Create("name", workspace.Name, "field", "requestedRole", "value", requestedRole));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceMembershipRequestDto>> Create(
        RequestWorkspaceMembershipRequest request, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<WorkspaceMembershipRequestDto>();
        if (workspaceValue is null) return WorkspaceAccessRefusals.Absent<WorkspaceMembershipRequestDto>(request.Name, Logger);

        var sees = await _access.MaySee(workspaceValue, ct).ConfigureAwait(false);
        if (!sees.IsSuccess) return sees.PassUp<WorkspaceMembershipRequestDto>();

        var asked = RoleAskedFor(workspaceValue, request.RequestedRole);
        if (!asked.IsSuccess) return asked.PassUp<WorkspaceMembershipRequestDto>();

        var policy = WorkspaceJoinPolicies.ByName(workspaceValue.JoinPolicy);
        if (ReferenceEquals(policy, WorkspaceJoinPolicies.NotFound) || !policy.AcceptsRequests)
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceJoinPolicyRefused"), Logger, ResultDetails.Create("name", request.Name, "reason", $"'{workspaceValue.JoinPolicy}' does not accept membership requests"));
        }

        if (CallerUserId() is not { } requestedByUserId)
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger, ResultDetails.Create("name", request.Name, "reason", "the caller could not be resolved"));
        }

        var autoApproved = policy.AutoApproves;
        var grantable = AutoApprovalGrantable(workspaceValue, autoApproved);
        if (!grantable.IsSuccess) return grantable.PassUp<WorkspaceMembershipRequestDto>();

        var now = DateTimeOffset.UtcNow;
        var membershipRequest = BuildRequestRow(request, workspaceValue.Id, requestedByUserId, autoApproved, now);

        // Read before the save: names that cannot be read refuse the request with nothing changed (FDW-10655).
        var names = await WorkspacePeople.OfRequests(
            [membershipRequest], null,
            Resolve<IUserConfigurationProvider>(), Resolve<IRoleConfigurationProvider>(), Resolve<IConfigurationGatewayProvider>(), ct).ConfigureAwait(false);
        if (!names.HasSucceeded(out var namesValue)) return names.PassUp<WorkspaceMembershipRequestDto>();

        // The request, and the membership an auto-approval grants, are children of the workspace
        // aggregate: one save writes both under the workspace's current row.
        workspaceValue.MembershipRequests.Add(membershipRequest);
        if (autoApproved)
            WorkspaceMembershipGrant.Grant(workspaceValue, membershipRequest, workspaceValue.AutoApproveRole!, requestedByUserId, now);

        var saved = await _workspaces.Update(
            workspaceValue, workspaceValue.Domain, workspaceValue.Implementation, workspaceValue.Name, ct).ConfigureAwait(false);
        if (!saved.IsSuccess) return saved.PassUp<WorkspaceMembershipRequestDto>();

        return Result<WorkspaceMembershipRequestDto>.Succeeded(WorkspaceMembershipRequestDtos.From(membershipRequest, namesValue!));
    }

    // Stored before AutoApproveRole was validated on write, a row may still lack a usable one: refused
    // with the reason rather than granting the role asked for (FDW-1070). Nothing to check otherwise.
    [ReturnsResultCodes(20010)]
    private Result AutoApprovalGrantable(IWorkspaceImplementationConfiguration workspace, bool autoApproved)
        => autoApproved
            ? WorkspaceLifecycleValidator.ValidateAutoApproveRole(workspace, workspace.JoinPolicy, workspace.AutoApproveRole, Logger)
            : Result.Succeeded();

    private static WorkspaceMembershipRequestConfiguration BuildRequestRow(
        RequestWorkspaceMembershipRequest request, Guid workspaceImplementationId, Guid requestedByUserId, bool autoApproved, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = $"{WorkspaceSubjectTypes.User.Name}:{requestedByUserId}:{workspaceImplementationId}",
        RequestedByUserId = requestedByUserId,
        SubjectType = WorkspaceSubjectTypes.User.Name,
        SubjectId = requestedByUserId,
        RequestedRole = request.RequestedRole,
        Justification = request.Justification,
        Status = autoApproved ? "Approved" : "Pending",
        ReviewedByUserId = autoApproved ? requestedByUserId : null,
        ReviewedAt = autoApproved ? now : null,
        ReviewNotes = autoApproved ? "Auto-approved by the workspace's join policy" : null,
        // Why stamped here: MsSqlInsertTranslator writes every mapped column explicitly, so the
        // unset CLR default (0001-01-01) would overwrite DEFAULT (sysdatetimeoffset()) rather
        // than deferring to it. (FDW-793)
        CreateDate = now,
    };
}
