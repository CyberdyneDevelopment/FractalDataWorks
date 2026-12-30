using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Data.Options;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.DataOwners;

/// <summary>
/// Judges the owner a create or an update of a data set states (FDW-8785): the kind is one a data set accepts, the owner is there, and the caller may use it.
/// </summary>
/// <remarks>
/// The kind and workspace checks are the ones a data configuration rule's owner gets (<see cref="DataOwnerChecks"/>), so the two cannot drift. A user owner must have an
/// account (<see cref="IUserNames"/> fails for one with none, and its own message is passed up). A workspace owner must also be one the caller may write to, because the data
/// set is put in it. An owner that is the stored one is not judged again: a workspace the caller can no longer see does not stop an update of something else.
/// A data set a workspace owns is given another owner only by a caller who may manage that workspace's data sets, and an update gives a data set to a workspace only
/// when the caller may attach it there (FDW-11065): the members of the owning workspace read its rows. That write also moves the link of a workspace that holds the data
/// set without being its stored owner, so the caller must be able to manage that workspace's data sets too (FDW-11068), as an attach as owned asks.
/// </remarks>
public sealed class DataSetOwnerService : IDataSetOwnerChecks
{
    private const string GrantPermission = "datasets:grant";

    private readonly ILogger<DataSetOwnerService> _logger;
    private readonly DataOwnerChecks _checks;
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _workspaceAccess;
    private readonly IUserNames _users;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly IWorkspaceResourceOwners _holders;

    /// <summary>Initializes a new instance of the <see cref="DataSetOwnerService"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">Answers a workspace owner by id.</param>
    /// <param name="workspaceAccess">Whether the caller may view and write a workspace owner.</param>
    /// <param name="users">Answers whether a user owner has an account.</param>
    /// <param name="authentication">Who the caller is.</param>
    /// <param name="organizations">Answers an organization owner by id.</param>
    /// <param name="holders">Answers the workspaces that hold a data set as owned.</param>
    public DataSetOwnerService(
        ILogger<DataSetOwnerService>? logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy workspaceAccess,
        IUserNames users,
        IAuthenticationContextAccessor authentication,
        IOrganizationConfigurationProvider organizations,
        IWorkspaceResourceOwners holders)
    {
        _logger = logger ?? NullLogger<DataSetOwnerService>.Instance;
        _workspaces = workspaces;
        _workspaceAccess = workspaceAccess;
        _users = users;
        _authentication = authentication;
        _holders = holders;
        _checks = new DataOwnerChecks(_logger.ForOwner<DataOwnerChecks>(), workspaces, workspaceAccess, organizations);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Check(string dataSetName, DataSetOwner stated, DataSetOwner? stored, CancellationToken cancellationToken = default)
    {
        if (stored is { } held && string.Equals(held.Kind, stated.Kind, StringComparison.Ordinal) && held.Id == stated.Id)
        {
            DataSetOwnerLog<DataSetOwnerService>.Unchanged(_logger, dataSetName, stated.Kind, stated.Id);
            return Result.Succeeded();
        }

        DataSetOwnerLog<DataSetOwnerService>.Checking(_logger, dataSetName, stated.Kind, stated.Id);

        if (DataOwnerChecks.KindRefusal(_logger, DataOptionOwnerKinds.ForDataSets(), stated.Kind) is { } unknownKind)
            return Failure.From(unknownKind);

        if (stated.Id == Guid.Empty)
            return Failure.From(DataOptionRulesLog<DataSetOwnerService>.OwnerNotFound(_logger, stated.Kind, stated.Id.ToString("D")));

        if (_authentication.Current is not { } caller || !Guid.TryParse(caller.UserId, out var callerUserId))
        {
            return Failure.From(
                DataSetsResultCodes.ByName("OwnerUnresolved"), _logger,
                ResultDetails.Create("name", dataSetName, "reason", "the caller cannot be named"));
        }

        var givable = await PresentWorkspaceRefusal(dataSetName, stored, caller, cancellationToken).ConfigureAwait(false);
        if (!givable.IsSuccess)
            return givable;

        if (ReferenceEquals(DataOptionOwnerKinds.ByName(stated.Kind), DataOptionOwnerKinds.User))
            return await UserRefusal(stated, cancellationToken).ConfigureAwait(false);

        var owner = await _checks.Refusals(stated.Kind, stated.Id, callerUserId, caller.ActiveTenantId, cancellationToken).ConfigureAwait(false);
        if (!owner.IsSuccess)
            return owner;

        return ReferenceEquals(DataOptionOwnerKinds.ByName(stated.Kind), DataOptionOwnerKinds.Workspace)
            ? await WorkspaceWriteRefusal(stated, cancellationToken).ConfigureAwait(false)
            : Result.Succeeded();
    }

    /// <summary>
    /// Checks that the caller may attach the data set to the workspace an update gives it to, and may take it from the workspaces that hold it; an owner that is not a
    /// workspace, or is the stored one, passes.
    /// </summary>
    /// <param name="dataSetId">The data set.</param>
    /// <param name="dataSetName">The data set's name.</param>
    /// <param name="stated">The owner the update states.</param>
    /// <param name="stored">The owner the data set has now, or null when it has none.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the refusal of one of the workspaces.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result> CheckAttach(
        Guid dataSetId, string dataSetName, DataSetOwner stated, DataSetOwner? stored, CancellationToken cancellationToken)
    {
        if (stated == stored || !ReferenceEquals(DataOptionOwnerKinds.ByName(stated.Kind), DataOptionOwnerKinds.Workspace))
            return Result.Succeeded();

        var found = (await _workspaces.Get(stated.Id, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(DataOptionRulesLog<DataSetOwnerService>.OwnerNotFound(_logger, stated.Kind, stated.Id.ToString("D"))));
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp();

        var attachable = await _workspaceAccess.MayAttachDataSet(foundValue!, dataSetId, cancellationToken).ConfigureAwait(false);
        return attachable.IsSuccess
            ? await HoldersRefusal(dataSetId, dataSetName, stated, stored, cancellationToken).ConfigureAwait(false)
            : attachable;
    }

    // The write moves every owning link to the stated workspace, so each other workspace that has one is asked; the stored owner was asked by Check.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> HoldersRefusal(
        Guid dataSetId, string dataSetName, DataSetOwner stated, DataSetOwner? stored, CancellationToken cancellationToken)
    {
        if (_authentication.Current is not { ActiveTenantId: { } tenantId } caller)
        {
            return Failure.From(
                DataSetsResultCodes.ByName("OwnerUnresolved"), _logger,
                ResultDetails.Create("name", dataSetName, "reason", "the caller has no active tenant"));
        }

        var holders = await _holders.Owners("DataSet", dataSetId, tenantId, cancellationToken).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var links))
            return holders.PassUp();

        foreach (var workspaceId in links!.Select(link => link.WorkspaceId).Where(id => id != stated.Id && id != stored?.Id).Distinct())
        {
            var givable = await TakeRefusal(dataSetName, workspaceId, caller, cancellationToken).ConfigureAwait(false);
            if (!givable.IsSuccess)
                return givable;
        }

        return Result.Succeeded();
    }

    // A data set no workspace owns passes.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> PresentWorkspaceRefusal(
        string dataSetName, DataSetOwner? stored, IAuthenticationContext caller, CancellationToken cancellationToken)
        => stored is { } present && ReferenceEquals(DataOptionOwnerKinds.ByName(present.Kind), DataOptionOwnerKinds.Workspace)
            ? await TakeRefusal(dataSetName, present.Id, caller, cancellationToken).ConfigureAwait(false)
            : Result.Succeeded();

    // Who may take a data set from a workspace: whoever manages its data sets, or, when the workspace is gone, whoever may grant data sets. A workspace the caller may
    // not view is not named in the refusal.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> TakeRefusal(string dataSetName, Guid workspaceId, IAuthenticationContext caller, CancellationToken cancellationToken)
    {
        var found = await _workspaces.Get(workspaceId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var workspace))
            return found.PassUp();

        if (workspace is null)
        {
            return PermissionCoverage.Covers(caller.Permissions, GrantPermission)
                ? Result.Succeeded()
                : Failure.From(DataSetOwnerLog<DataSetOwnerService>.PresentWorkspaceGone(_logger, dataSetName, GrantPermission));
        }

        var manages = await _workspaceAccess.MayManageItems(workspace, "DataSet", cancellationToken).ConfigureAwait(false);
        if (!manages.IsFailure || !WorkspaceAccessRefusals.Hides(manages))
            return manages;

        // The policy's refusal goes to the log only: it tells that the workspace is there.
        manages.LogAndEnd(reason => DataOptionRulesLog<DataSetOwnerService>.OwnerViewRefused(_logger, caller.UserId, workspaceId.ToString("D"), reason.Message));
        return Failure.From(DataSetOwnerLog<DataSetOwnerService>.PresentWorkspaceHidden(_logger, dataSetName));
    }

    // A user is an owner when it has an account; the user names service fails for one with none, and its own message says so.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> UserRefusal(DataSetOwner stated, CancellationToken cancellationToken)
    {
        var account = await _users.Get(stated.Id, cancellationToken).ConfigureAwait(false);
        return account.IsSuccess ? Result.Succeeded() : account.PassUp();
    }

    // The data set is put in a workspace that owns it, so the caller must be allowed to add data sets there; the policy's own refusal is passed up.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> WorkspaceWriteRefusal(DataSetOwner stated, CancellationToken cancellationToken)
    {
        // A failed read is passed up with its own messages; only a workspace that is not there answers OwnerNotFound (FDW-8952).
        var found = (await _workspaces.Get(stated.Id, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(DataOptionRulesLog<DataSetOwnerService>.OwnerNotFound(_logger, stated.Kind, stated.Id.ToString("D"))));
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp();

        return await _workspaceAccess.MayAddItems(foundValue!, "DataSet", cancellationToken).ConfigureAwait(false);
    }
}
