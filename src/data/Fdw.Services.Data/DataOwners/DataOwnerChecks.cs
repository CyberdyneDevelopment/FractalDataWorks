using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Options;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.DataOwners;

/// <summary>
/// The checks every owner gets, whatever it owns (FDW-8785): a data configuration rule's owner and a data set's owner are judged by this one piece, so the two cannot drift.
/// </summary>
/// <remarks>
/// A kind is judged against the kinds the use accepts (<see cref="DataOptionOwnerKinds.ForRules"/> or <see cref="DataOptionOwnerKinds.ForDataSets"/>). A workspace owner must exist
/// (<c>OwnerNotFound</c>) and the workspace access policy must let the caller view it (<c>OwnerNotVisible</c>); a policy that cannot tell fails with its own message, never as not
/// visible, which would hide an outage. An organization owner is not checked here: no access policy says who may view an organization, so this layer does not invent one.
/// </remarks>
public sealed class DataOwnerChecks
{
    private readonly ILogger _logger;
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _workspaceAccess;

    /// <summary>Initializes a new instance of the <see cref="DataOwnerChecks"/> class.</summary>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="workspaces">Answers a workspace owner by id.</param>
    /// <param name="workspaceAccess">Whether the caller may view a workspace owner.</param>
    public DataOwnerChecks(ILogger? logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy workspaceAccess)
    {
        _logger = logger ?? NullLogger.Instance;
        _workspaces = workspaces;
        _workspaceAccess = workspaceAccess;
    }

    /// <summary>Checks an owner kind against the kinds one use accepts.</summary>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="accepted">The kinds the use accepts, from <see cref="DataOptionOwnerKinds.ForRules"/> or <see cref="DataOptionOwnerKinds.ForDataSets"/>.</param>
    /// <param name="ownerKind">The kind the caller stated.</param>
    /// <returns>Null when the kind is accepted; <c>OwnerKindNotFound</c>, listing the kinds the use accepts, when it is not.</returns>
    public static IGenericMessage? KindRefusal(ILogger logger, IReadOnlyList<IDataOptionOwnerKind> accepted, string ownerKind)
        => accepted.Any(kind => string.Equals(kind.Name, ownerKind, StringComparison.Ordinal))
            ? null
            : DataOptionRulesLog.OwnerKindNotFound(logger, ownerKind, string.Join(", ", accepted.Select(known => known.Name)));

    /// <summary>Checks that a workspace owner is there and that the caller may view it; any other kind passes (an organization is not checked, a user is checked by the use that takes one).</summary>
    /// <param name="ownerKind">The owner's kind.</param>
    /// <param name="ownerId">The owner's id.</param>
    /// <param name="callerUserId">The caller, named in <c>OwnerNotVisible</c>.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Null when the owner passes; why not otherwise.</returns>
    public async Task<IReadOnlyList<IGenericMessage>?> Refusals(string ownerKind, Guid ownerId, Guid callerUserId, CancellationToken cancellationToken = default)
    {
        if (!ReferenceEquals(DataOptionOwnerKinds.ByName(ownerKind), DataOptionOwnerKinds.Workspace))
            return null;

        // A failed read is refused with its own messages; only a workspace that is not there answers OwnerNotFound (FDW-8952).
        var found = (await _workspaces.Get(ownerId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IWorkspaceImplementationConfiguration>.Failure(DataOptionRulesLog.OwnerNotFound(_logger, ownerKind, ownerId.ToString("D"))));
        if (found.IsFailure)
            return found.Messages.ToList();

        var viewable = await _workspaceAccess.MayView(found.Value!, cancellationToken).ConfigureAwait(false);
        if (viewable.IsSuccess)
            return null;

        return WorkspaceAccessRefusals.IsUndetermined(viewable)
            ? viewable.Messages.ToList()
            : [DataOptionRulesLog.OwnerNotVisible(_logger, callerUserId.ToString("D"), ownerKind, ownerId.ToString("D"))];
    }
}
