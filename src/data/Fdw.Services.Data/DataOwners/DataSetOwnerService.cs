using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Data.Options;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Logging;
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
/// </remarks>
public sealed class DataSetOwnerService : IDataSetOwnerChecks
{
    private readonly ILogger _logger;
    private readonly DataOwnerChecks _checks;
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _workspaceAccess;
    private readonly IUserNames _users;
    private readonly IAuthenticationContextAccessor _authentication;

    /// <summary>Initializes a new instance of the <see cref="DataSetOwnerService"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="workspaces">Answers a workspace owner by id.</param>
    /// <param name="workspaceAccess">Whether the caller may view and write a workspace owner.</param>
    /// <param name="users">Answers whether a user owner has an account.</param>
    /// <param name="authentication">Who the caller is.</param>
    public DataSetOwnerService(
        ILogger<DataSetOwnerService>? logger,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy workspaceAccess,
        IUserNames users,
        IAuthenticationContextAccessor authentication)
    {
        _logger = logger ?? NullLogger<DataSetOwnerService>.Instance;
        _workspaces = workspaces;
        _workspaceAccess = workspaceAccess;
        _users = users;
        _authentication = authentication;
        _checks = new DataOwnerChecks(_logger, workspaces, workspaceAccess);
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Check(string dataSetName, DataSetOwner stated, DataSetOwner? stored, CancellationToken cancellationToken = default)
    {
        if (stored is { } held && string.Equals(held.Kind, stated.Kind, StringComparison.Ordinal) && held.Id == stated.Id)
        {
            DataSetOwnerLog.Unchanged(_logger, dataSetName, stated.Kind, stated.Id);
            return GenericResult.Success();
        }

        DataSetOwnerLog.Checking(_logger, dataSetName, stated.Kind, stated.Id);

        if (DataOwnerChecks.KindRefusal(_logger, DataOptionOwnerKinds.ForDataSets(), stated.Kind) is { } unknownKind)
            return GenericResult.Failure(unknownKind);

        if (stated.Id == Guid.Empty)
            return GenericResult.Failure(DataOptionRulesLog.OwnerNotFound(_logger, stated.Kind, stated.Id.ToString("D")));

        if (_authentication.Current is not { } caller || !Guid.TryParse(caller.UserId, out var callerUserId))
        {
            return GenericResult.Failure(
                DataSetsResultCodes.ByName("OwnerUnresolved"), _logger,
                ResultDetails.Create("name", dataSetName, "reason", "the caller cannot be named"));
        }

        if (ReferenceEquals(DataOptionOwnerKinds.ByName(stated.Kind), DataOptionOwnerKinds.User))
            return await UserRefusal(stated, cancellationToken).ConfigureAwait(false);

        if (await _checks.Refusals(stated.Kind, stated.Id, callerUserId, cancellationToken).ConfigureAwait(false) is { } refused)
            return GenericResult.Failure(refused);

        return ReferenceEquals(DataOptionOwnerKinds.ByName(stated.Kind), DataOptionOwnerKinds.Workspace)
            ? await WorkspaceWriteRefusal(stated, cancellationToken).ConfigureAwait(false)
            : GenericResult.Success();
    }

    // A user is an owner when it has an account; the user names service fails for one with none, and its own message says so.
    private async Task<IGenericResult> UserRefusal(DataSetOwner stated, CancellationToken cancellationToken)
    {
        var account = await _users.Get(stated.Id, cancellationToken).ConfigureAwait(false);
        return account.IsSuccess ? GenericResult.Success() : account;
    }

    // The data set is put in a workspace that owns it, so the caller must be allowed to add data sets there; the policy's own refusal is passed up.
    private async Task<IGenericResult> WorkspaceWriteRefusal(DataSetOwner stated, CancellationToken cancellationToken)
    {
        // A failed read is passed up with its own messages; only a workspace that is not there answers OwnerNotFound (FDW-8952).
        var found = (await _workspaces.Get(stated.Id, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IWorkspaceImplementationConfiguration>.Failure(DataOptionRulesLog.OwnerNotFound(_logger, stated.Kind, stated.Id.ToString("D"))));
        if (found.IsFailure)
            return found;

        return await _workspaceAccess.MayAddItems(found.Value!, "DataSet", cancellationToken).ConfigureAwait(false);
    }
}
