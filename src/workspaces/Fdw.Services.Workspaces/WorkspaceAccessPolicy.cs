using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Decides who may view, change and query a workspace, who may find one to ask to join, and who may
/// grant a data set through one.
/// </summary>
/// <remarks>
/// <para>
/// Access is additive (FDW-936): the platform permission OR standing in the workspace, never both
/// required. Standing is owning it, or a membership that is in effect and whose role answers the
/// question; for viewing, the workspace's visibility can grant it too. Admins and operators
/// therefore reach every workspace through their permission, and a member reaches theirs whether or
/// not their role carries the permission.
/// </para>
/// <para>
/// Viewing is having it (FDW-937): a workspace is listed for exactly the callers who may view it, and
/// every refusal to a caller who may not view it is a 404, so no answer confirms a workspace the
/// caller does not have. Finding one to ask to join (<see cref="MaySee"/>) is the only wider question,
/// and only the membership request asks it.
/// </para>
/// <para>
/// Rows are the exception visibility never grants. Querying the data sets attached to a workspace
/// needs ownership, a membership whose role reads, or <c>workspaces:query</c> -- so a principal
/// confined by membership to one workspace cannot read another just because it is Open (FDW-876).
/// </para>
/// <para>
/// One person's own workspace (<see cref="IWorkspaceImplementationConfiguration.IsPersonal"/>) is the other exception: only its owner is answered,
/// and only about the items in it. The workspace itself is a 404 for everyone, so no list, page or request names it.
/// </para>
/// <para>
/// What a member may do is their role's: <see cref="WorkspaceRoles"/> finds it among Owner, Steward and the
/// roles the workspace states itself. A role opens the workspace, may change it or manage its members, and
/// states for each type of item whether it lists, reads, adds and changes them. The other answers are read off
/// an option -- <see cref="WorkspaceQuestionBase"/> and <see cref="WorkspaceItemQuestionBase"/> carry each
/// question's rule, refusal code and reason, <see cref="WorkspaceMemberStateBase"/> says whether someone is
/// here, <see cref="WorkspaceVisibilityBase"/> what a non-member gets -- so one added later arrives with its own answer.
/// Fail-closed throughout: an unresolvable caller or a name this deployment does not know is a refusal
/// with the reason, never an assumption that it was probably fine. An unreadable role list is not a
/// refusal but <c>WorkspaceAccessUndetermined</c>: answering an outage as "no access" would hide it.
/// </para>
/// <para>
/// Role memberships match against the roles baked into the caller's token, and platform permissions
/// against its baked permissions -- the same sets every other check reads, resolved at sign-in, so a
/// revocation takes effect when the token is renewed.
/// </para>
/// </remarks>
public sealed class WorkspaceAccessPolicy : IWorkspaceAccessPolicy
{
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IRoleConfigurationProvider _roles;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly ILogger<WorkspaceAccessPolicy> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceAccessPolicy"/> class.</summary>
    /// <param name="authContext">Supplies the calling user.</param>
    /// <param name="roles">Resolves the caller's role names to the ids a membership records.</param>
    /// <param name="dataSets">Resolves a data set as the caller, for deciding whether they may grant it.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceAccessPolicy(
        IAuthenticationContextAccessor authContext,
        IRoleConfigurationProvider roles,
        IDataSetConfigurationProvider dataSets,
        ILogger<WorkspaceAccessPolicy>? logger = null)
    {
        _authContext = authContext;
        _roles = roles;
        _dataSets = dataSets;
        _logger = logger ?? NullLogger<WorkspaceAccessPolicy>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MaySee(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        return Answer(workspace, WorkspaceQuestions.See, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MayView(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        return Answer(workspace, WorkspaceQuestions.View, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MayWrite(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        return Answer(workspace, WorkspaceQuestions.Write, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> ManagesAsMember(
        IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default)
    {
        var (held, unresolved, roleRead) = await StandingOf(workspace, cancellationToken).ConfigureAwait(false);
        return !roleRead.IsSuccess
            ? Undetermined(workspace.Name, unresolved, roleRead).PassUp<bool>()
            : Result<bool>.Succeeded(held is not null && held.RightsByStanding(WorkspaceItemTypes.ByName(itemType)).MayManage);
    }

    /// <inheritdoc />
    [ReturnsResultCodes(90005, 91010)]
    public async Task<Result<bool>> StandsAsMember(
        IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default)
    {
        var (held, unresolved, roleRead) = await StandingOf(workspace, cancellationToken).ConfigureAwait(false);
        return !roleRead.IsSuccess
            ? Undetermined(workspace.Name, unresolved, roleRead).PassUp<bool>()
            : Result<bool>.Succeeded(
                held is not null && (held.RightsByStanding(WorkspaceItemTypes.ByName(itemType)).MayManage || held.Roles.Any(role => role.MayManageMembers)));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, WorkspaceItemStanding>>> ManageStandings(
        IReadOnlyList<IWorkspaceImplementationConfiguration> workspaces, string itemType, CancellationToken cancellationToken = default)
    {
        var answers = new Dictionary<Guid, WorkspaceItemStanding>();
        if (workspaces.Count == 0)
            return Result<IReadOnlyDictionary<Guid, WorkspaceItemStanding>>.Succeeded(answers);

        var caller = await Caller(cancellationToken).ConfigureAwait(false);
        if (!caller.RoleRead.IsSuccess)
        {
            return Undetermined(workspaces[0].Name, caller.Unresolved, caller.RoleRead)
                .PassUp<IReadOnlyDictionary<Guid, WorkspaceItemStanding>>();
        }

        var asked = WorkspaceItemTypes.ByName(itemType);
        foreach (var workspace in workspaces)
        {
            var held = caller.Resolved is { } resolved ? StandingIn(workspace, resolved) : null;
            answers[workspace.Id] = new WorkspaceItemStanding(
                held is not null && held.RightsByStanding(asked).MayManage, held is not null && held.RightsOn(asked).MayManage);
        }

        return Result<IReadOnlyDictionary<Guid, WorkspaceItemStanding>>.Succeeded(answers);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MayViewItems(
        IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default)
        => Answer(workspace, itemType, WorkspaceItemQuestions.View, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MayReadItems(
        IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default)
        => Answer(workspace, itemType, WorkspaceItemQuestions.Read, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MayAddItems(
        IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default)
        => Answer(workspace, itemType, WorkspaceItemQuestions.Add, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MayManageItems(
        IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default)
        => Answer(workspace, itemType, WorkspaceItemQuestions.Manage, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WorkspaceItemAccess>> ItemAccess(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        var (held, unresolved, roleRead) = await StandingOf(workspace, cancellationToken).ConfigureAwait(false);
        var viewed = Decide(workspace, WorkspaceQuestions.View, held, unresolved, roleRead);
        return !viewed.IsSuccess || held is null
            ? viewed.PassUp<WorkspaceItemAccess>()
            : Result<WorkspaceItemAccess>.Succeeded(new WorkspaceItemAccess(held));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WorkspaceItemRights>> ItemRights(
        IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default)
    {
        var (held, unresolved, roleRead) = await StandingOf(workspace, cancellationToken).ConfigureAwait(false);
        var viewed = Decide(workspace, itemType, WorkspaceItemQuestions.View, held, unresolved, roleRead);
        return !viewed.IsSuccess || held is null
            ? viewed.PassUp<WorkspaceItemRights>()
            : Result<WorkspaceItemRights>.Succeeded(held.RightsOn(WorkspaceItemTypes.ByName(itemType)));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MayManageRoles(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
        => Answer(workspace, WorkspaceQuestions.ManageRoles, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> MayManageMembers(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        return Answer(workspace, WorkspaceQuestions.ManageMembers, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MayManageRole(
        IWorkspaceImplementationConfiguration workspace, IWorkspaceRole role, CancellationToken cancellationToken = default)
    {
        var (held, unresolved, roleRead) = await StandingOf(workspace, cancellationToken).ConfigureAwait(false);
        var manages = Decide(workspace, WorkspaceQuestions.ManageMembers, held, unresolved, roleRead);
        if (!manages.IsSuccess) return manages;

        return held!.Outranks(role)
            ? Result.Succeeded()
            : Deny("WorkspaceMemberRankExceeded", workspace.Name,
                $"the role '{role.Name}' ranks above every role through which the caller manages members");
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MayAttachDataSet(
        IWorkspaceImplementationConfiguration workspace, Guid dataSetId, CancellationToken cancellationToken = default)
    {
        var dataSetText = dataSetId.ToString("D", CultureInfo.InvariantCulture);
        DataSetGrantLog<WorkspaceAccessPolicy>.DecidingGrant(_logger, workspace.Name, dataSetText);

        var adds = await Answer(workspace, "DataSet", WorkspaceItemQuestions.Add, cancellationToken).ConfigureAwait(false);
        if (!adds.IsSuccess) return adds;

        var dataSet = await _dataSets.Get(dataSetId, cancellationToken).ConfigureAwait(false);
        if (!dataSet.HasSucceeded(out var dataSetValue)) return dataSet.PassUp();
        if (dataSetValue is null)
        {
            return Failure.From(WorkspacesResultCodes.ByName("DataSetNotVisible"), _logger, ResultDetails.Create("dataSet", dataSetText));
        }

        if (!HoldsGrant(_authContext.Current, dataSetId))
        {
            return Failure.From(WorkspacesResultCodes.ByName("DataSetGrantNotPermitted"), _logger, ResultDetails.Create("dataSet", dataSetValue.Name, "name", workspace.Name,
                    "reason", "the caller holds neither datasets:grant nor datasets/{id}:grant for it"));
        }

        DataSetGrantLog<WorkspaceAccessPolicy>.GrantHeld(_logger, workspace.Name, dataSetText);
        return Result.Succeeded();
    }

    // A grant for the data set: the tenant-wide permission, the one for this set, or a wildcard, as PermissionCoverage decides. The
    // token's permissions are its tenant's, so datasets:grant is a grant over that tenant's data sets.
    private static bool HoldsGrant(IAuthenticationContext? caller, Guid dataSetId)
    {
        if (caller is null)
            return false;

        var forThisSet = string.Create(CultureInfo.InvariantCulture, $"datasets/{dataSetId:D}:grant");
        return PermissionCoverage.Covers(caller.Permissions, forThisSet);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Answer(
        IWorkspaceImplementationConfiguration workspace, IWorkspaceQuestion question, CancellationToken cancellationToken)
    {
        var (held, unresolved, roleRead) = await StandingOf(workspace, cancellationToken).ConfigureAwait(false);
        return Decide(workspace, question, held, unresolved, roleRead);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Answer(
        IWorkspaceImplementationConfiguration workspace, string itemType, IWorkspaceItemQuestion question, CancellationToken cancellationToken)
    {
        var (held, unresolved, roleRead) = await StandingOf(workspace, cancellationToken).ConfigureAwait(false);
        return Decide(workspace, itemType, question, held, unresolved, roleRead);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result Decide(
        IWorkspaceImplementationConfiguration workspace, string itemType, IWorkspaceItemQuestion question, WorkspaceStanding? held, string unresolved,
        Result<IReadOnlyCollection<Guid>> roleRead)
    {
        if (!roleRead.IsSuccess)
            return Undetermined(workspace.Name, unresolved, roleRead);
        if (held is null)
            return Deny(question.RefusalCode(views: false), workspace.Name, unresolved);

        return question.Grants(held.RightsOn(WorkspaceItemTypes.ByName(itemType)))
            ? Result.Succeeded()
            : Deny(question.RefusalCode(views: WorkspaceQuestions.View.Grants(held)), workspace.Name, string.Concat(question.Reason, " (item type ", itemType, ")"));
    }

    // One question answered from a standing already worked out, so a caller asking a second thing of the
    // same standing (MayManageRole's rank) does not read the roles twice.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result Decide(
        IWorkspaceImplementationConfiguration workspace, IWorkspaceQuestion question, WorkspaceStanding? held, string unresolved, Result<IReadOnlyCollection<Guid>> roleRead)
    {
        if (!roleRead.IsSuccess)
            return Undetermined(workspace.Name, unresolved, roleRead);
        if (held is null)
            return Deny(question.RefusalCode(views: false), workspace.Name, unresolved);

        // Every question about the workspace itself is asked to show or change it, and a personal one is shown to nobody. Its owner is answered about the items only.
        if (workspace.IsPersonal)
            return Deny(question.RefusalCode(views: false), workspace.Name, "it is one person's own workspace, which is shown to nobody");

        if (question.Grants(held))
            return Result.Succeeded();

        // Whether the caller has the workspace at all is what separates a 404 from a 403: one they may
        // view is no secret, so refusing a change to it says so.
        return Deny(question.RefusalCode(views: WorkspaceQuestions.View.Grants(held)), workspace.Name, question.Reason);
    }

    // The caller's standing, or -- when it cannot be worked out -- why not. The reason travels to the
    // refusal, which carries it under the refusal's own code; there is no separate failure to report.
    // RoleRead is the read of the caller's roles: anything but a success means the decision cannot be made.
    private async Task<(WorkspaceStanding? Held, string Unresolved, Result<IReadOnlyCollection<Guid>> RoleRead)> StandingOf(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken)
    {
        var caller = await Caller(cancellationToken).ConfigureAwait(false);
        return caller.Resolved is { } resolved
            ? (StandingIn(workspace, resolved), string.Empty, caller.RoleRead)
            : (null, caller.Unresolved, caller.RoleRead);
    }

    // Who is asking, with the ids of their roles, read once however many workspaces the answer is about.
    private async Task<(ResolvedCaller? Resolved, string Unresolved, Result<IReadOnlyCollection<Guid>> RoleRead)> Caller(CancellationToken cancellationToken)
    {
        // Who the caller is decides a refusal; what could not be read decides nothing. A missing
        // context or a non-Guid principal (a service identity) is simply not a member. An unreadable
        // role store is an outage, and answering it as "no access" would hide it (FDW-937). A caller whose roles are never read
        // holds no workspace roles: that is what not being a member means, so their read is a success with none.
        if (_authContext.Current is not { } caller)
            return (null, "no authentication context", Result<IReadOnlyCollection<Guid>>.Succeeded([]));
        if (!Guid.TryParse(caller.UserId, out var callerUserId))
            return (null, "the caller's UserId is not a Guid", Result<IReadOnlyCollection<Guid>>.Succeeded([]));

        var callerRoleIds = await ResolveRoleIds(caller, cancellationToken).ConfigureAwait(false);
        if (!callerRoleIds.HasSucceeded(out var callerRoleIdsValue) || callerRoleIdsValue is null)
            return (null, "the caller's roles could not be read", callerRoleIds.PassUp<IReadOnlyCollection<Guid>>());

        return (new ResolvedCaller(callerUserId, [.. caller.Permissions], callerRoleIdsValue), string.Empty, callerRoleIds);
    }

    private static WorkspaceStanding StandingIn(IWorkspaceImplementationConfiguration workspace, ResolvedCaller caller)
        => workspace.IsPersonal
        ? new(workspace.Id, workspace.OwnerUserId == caller.UserId, [], [], WorkspaceVisibilities.NotFound) // nothing but owning it opens it
        : new(
            workspace.Id,
            workspace.OwnerUserId == caller.UserId,
            caller.Permissions,
            [.. workspace.Members
                .Where(m => InEffectFor(m, caller.UserId, caller.RoleIds))
                .Select(m => WorkspaceRoles.ByName(workspace, m.MemberRole))
                .Where(WorkspaceRoles.IsKnown)],
            VisibilityOf(workspace));

    // A membership counts only while current, undeleted, in a state that grants membership, and held
    // by this caller -- directly or through a role they hold. A role the workspace does not have grants
    // nothing, so such a membership is left out.
    private static bool InEffectFor(
        WorkspaceMemberConfiguration member, Guid callerUserId, IReadOnlyCollection<Guid> callerRoleIds)
    {
        if (!member.IsCurrent || member.IsDeleted)
            return false;
        if (WorkspaceMemberStates.ByName(member.State) is not { GrantsMembership: true })
            return false;
        return WorkspaceSubjectTypes.ByName(member.SubjectType)
            .Holds(member.SubjectId, callerUserId, callerRoleIds);
    }

    // A workspace with no visibility recorded grants nothing through it -- the same answer as a name
    // this deployment does not know. Ownership, membership and the platform permission still apply.
    private static IWorkspaceVisibility VisibilityOf(IWorkspaceImplementationConfiguration workspace)
        => string.IsNullOrWhiteSpace(workspace.Visibility)
            ? WorkspaceVisibilities.NotFound
            : WorkspaceVisibilities.ByName(workspace.Visibility);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyCollection<Guid>>> ResolveRoleIds(
        IAuthenticationContext caller, CancellationToken cancellationToken)
    {
        // Read through Get rather than GetAllRoles: GetAllRoles answers an unreadable store with an
        // empty list, which here would read as "this caller holds no roles" and deny for the wrong
        // reason. The refusal is the same either way; what the operator is told is not.
        // The role rows alone, without their descriptions: a broken one says nothing about who the caller is (FDW-10803).
        var all = await _roles.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue) || allValue is null)
            return all.PassUp<IReadOnlyCollection<Guid>>();

        return Result<IReadOnlyCollection<Guid>>.Succeeded([.. allValue
                .Where(r => r.IsCurrent && !r.IsDeleted && caller.Roles.Contains(r.Name, StringComparer.OrdinalIgnoreCase))
                .Select(r => r.Id)]);
    }

    // A decision that could not be made carries the read behind it: a failed read is chained under WorkspaceAccessUndetermined, and a
    // cancelled one stays cancelled (Chain keeps a cancel whole), so a cancel is never answered as an outage (FDW-6830). A read that
    // answered with no value has no result to carry.
    [ReturnsResultCodes(90005)]
    private Result Undetermined(string workspaceName, string reason, Result<IReadOnlyCollection<Guid>> roleRead)
        => roleRead.IsNone
            ? Deny("WorkspaceAccessUndetermined", workspaceName, reason)
            : roleRead.PassUp().Chain(WorkspacesResultCodes.ByName("WorkspaceAccessUndetermined"), _logger, ResultDetails.Create("name", workspaceName, "reason", reason));

    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(refusalCode), Collection = typeof(WorkspacesResultCodes))]
    private Result Deny(string refusalCode, string workspaceName, string reason)
        => Failure.From(WorkspacesResultCodes.ByName(refusalCode), _logger, ResultDetails.Create("name", workspaceName, "reason", reason));

    // A caller who could be resolved: their user Id, their token's permissions and the ids of the roles they hold.
    private sealed record ResolvedCaller(Guid UserId, IReadOnlyCollection<string> Permissions, IReadOnlyCollection<Guid> RoleIds);
}
