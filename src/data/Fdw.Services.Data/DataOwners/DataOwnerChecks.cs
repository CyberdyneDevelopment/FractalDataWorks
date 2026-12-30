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
using Fdw.Services.Multitenancy.Abstractions;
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
/// visible, which would hide an outage. An organization owner must be one of the tenant the caller acts in (FDW-11068): one that is not there and one of another tenant get the
/// same <c>OwnerNotFound</c>, so the refusal does not tell which organizations other tenants hold.
/// </remarks>
public sealed class DataOwnerChecks
{
    private readonly ILogger<DataOwnerChecks> _logger;
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _workspaceAccess;
    private readonly IOrganizationConfigurationProvider _organizations;

    /// <summary>Initializes a new instance of the <see cref="DataOwnerChecks"/> class.</summary>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="workspaces">Answers a workspace owner by id.</param>
    /// <param name="workspaceAccess">Whether the caller may view a workspace owner.</param>
    /// <param name="organizations">Answers an organization owner by id.</param>
    public DataOwnerChecks(
        ILogger<DataOwnerChecks>? logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy workspaceAccess, IOrganizationConfigurationProvider organizations)
    {
        _logger = logger ?? NullLogger<DataOwnerChecks>.Instance;
        _workspaces = workspaces;
        _workspaceAccess = workspaceAccess;
        _organizations = organizations;
    }

    /// <summary>Checks an owner kind against the kinds one use accepts.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="accepted">The kinds the use accepts, from <see cref="DataOptionOwnerKinds.ForRules"/> or <see cref="DataOptionOwnerKinds.ForDataSets"/>.</param>
    /// <param name="ownerKind">The kind the caller stated.</param>
    /// <returns>Null when the kind is accepted; <c>OwnerKindNotFound</c>, listing the kinds the use accepts, when it is not.</returns>
    [ReturnsResultCodes(31687)]
    public static IGenericMessage? KindRefusal<TOwner>(ILogger<TOwner> logger, IReadOnlyList<IDataOptionOwnerKind> accepted, string ownerKind)
        => accepted.Any(kind => string.Equals(kind.Name, ownerKind, StringComparison.Ordinal))
            ? null
            : DataOptionRulesLog<TOwner>.OwnerKindNotFound(logger, ownerKind, string.Join(", ", accepted.Select(known => known.Name)));

    /// <summary>
    /// Checks that a workspace owner is there and that the caller may view it, and that an organization owner is one of the caller's tenant. A user passes: the use that takes one checks it.
    /// </summary>
    /// <param name="ownerKind">The owner's kind.</param>
    /// <param name="ownerId">The owner's id.</param>
    /// <param name="callerUserId">The caller, named in <c>OwnerNotVisible</c>.</param>
    /// <param name="callerTenantId">The tenant the caller acts in, or null for none: then no organization passes.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A success when the owner passes; the refusal otherwise (FDW-7071: the answer is a result). Only a failure is a refusal: a read or a check that did not
    /// succeed without failing (a cancel) is passed up whole, never answered as not found or not visible.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Refusals(string ownerKind, Guid ownerId, Guid callerUserId, Guid? callerTenantId, CancellationToken cancellationToken = default)
    {
        var kind = DataOptionOwnerKinds.ByName(ownerKind);
        if (ReferenceEquals(kind, DataOptionOwnerKinds.Organization))
            return await OrganizationRefusal(ownerKind, ownerId, callerTenantId, cancellationToken).ConfigureAwait(false);

        if (!ReferenceEquals(kind, DataOptionOwnerKinds.Workspace))
            return Result.Succeeded();

        // A failed read is passed up with its own code; only a workspace that is not there answers OwnerNotFound (FDW-8952).
        var found = (await _workspaces.Get(ownerId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(DataOptionRulesLog<DataOwnerChecks>.OwnerNotFound(_logger, ownerKind, ownerId.ToString("D"))));
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp();

        var viewable = await _workspaceAccess.MayView(foundValue!, cancellationToken).ConfigureAwait(false);
        // A policy that cannot tell fails with its own message, never as not visible, which would hide an outage.
        if (!viewable.IsFailure || WorkspaceAccessRefusals.IsUndetermined(viewable))
            return viewable;

        // The caller is told OwnerNotVisible and not the policy's own refusal, which holds the title of a workspace the caller may not see.
        viewable.LogAndEnd(reason => DataOptionRulesLog<DataOwnerChecks>.OwnerViewRefused(_logger, callerUserId.ToString("D"), ownerId.ToString("D"), reason.Message));
        return Failure.From(DataOptionRulesLog<DataOwnerChecks>.OwnerNotVisible(_logger, callerUserId.ToString("D"), ownerKind, ownerId.ToString("D")));
    }

    // Only an organization that is not there or is of another tenant is not found; a failed read and a cancel are passed up whole.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> OrganizationRefusal(string ownerKind, Guid ownerId, Guid? callerTenantId, CancellationToken cancellationToken)
    {
        var read = await _organizations.Get(ownerId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var organization))
            return read.PassUp();

        return organization is not null && organization.TenantId == callerTenantId
            ? Result.Succeeded()
            : Failure.From(DataOptionRulesLog<DataOwnerChecks>.OwnerNotFound(_logger, ownerKind, ownerId.ToString("D")));
    }
}
