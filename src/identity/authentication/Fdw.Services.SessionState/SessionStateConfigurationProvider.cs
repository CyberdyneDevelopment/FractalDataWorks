using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.SessionState.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using CmdBuilders = Fdw.Commands.Data.Extensions;

namespace Fdw.Services.SessionState;

/// <summary>
/// Owns all ConfigurationDb gateway access for the SessionState domain.
/// Services in the SessionState domain inject this provider — never IConfigurationGateway directly.
/// </summary>
/// <remarks>
/// SessionState uses upsert semantics (update-if-exists, insert-if-new) rather than the
/// version-on-write pattern used by named configurations. The provider exposes typed methods
/// for each operation so gateway details stay entirely in this class.
/// </remarks>
public class SessionStateConfigurationProvider
{
    private static string DataStoreName => PlatformConnection.Name;
    private const string PathName = "settings";
    private const string ContainerName = "SessionState";

    private readonly IConfigurationGatewayProvider _gatewayProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionStateConfigurationProvider"/> class.
    /// </summary>
    /// <param name="gatewayProvider">Resolves the gateway for this provider's store.</param>
    /// <param name="logger">Optional logger instance.</param>
    /// <remarks>
    /// The provider selects its own gateway. <see cref="DataStoreName"/> names the connection once,
    /// here, so no caller can hand this domain a gateway over a different store.
    /// </remarks>
    public SessionStateConfigurationProvider(
        IConfigurationGatewayProvider gatewayProvider,
        ILogger<SessionStateConfigurationProvider>? logger = null)
    {
        _gatewayProvider = gatewayProvider;
        _logger = logger ?? NullLogger<SessionStateConfigurationProvider>.Instance;
    }

    /// <summary>The gateway over this provider's store.</summary>
    /// <remarks>
    /// Throws rather than returning a result, for the same reason the constructor throws on a null
    /// dependency: a connection this domain declares and the host does not is a configuration error,
    /// not a condition a caller can handle. The connection is named so the message says what to fix.
    /// </remarks>
    private IConfigurationGateway Gateway()
    {
        var read = _gatewayProvider.Get(DataStoreName);
        if (read.IsFailure)
        {
            throw new InvalidOperationException(
                $"No configuration gateway is available for connection '{DataStoreName}'. "
                + $"It must be declared in the host's configurationSchema.json. Reason: {read.FailureReason().Message}");
        }

        return read.Value
            ?? throw new InvalidOperationException(
                $"No configuration gateway is available for connection '{DataStoreName}'. "
                + "It must be declared in the host's configurationSchema.json.");
    }

    /// <summary>
    /// Queries for an existing session state record by user and key.
    /// Returns null if not found (not a failure condition).
    /// </summary>
    /// <param name="userId">The parsed user GUID.</param>
    /// <param name="key">The state key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching record, or null if not found.</returns>
    public virtual async Task<IGenericResult<SessionStateRecord?>> GetRecord(
        Guid userId, string key, CancellationToken cancellationToken = default)
    {
        SessionStateConfigurationProviderLog.GetRecordTrace(_logger, userId, key);

        var command = Query.From<SessionStateRecord>(DataStoreName, PathName, ContainerName)
            .Where(r => r.UserId).Equal(userId)
            .Where(r => r.StateKey).Equal(key)
            .Build();

        var result = await Gateway().Execute<IEnumerable<SessionStateRecord>>(command, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            return GenericResult.Caused(
                result,
                SessionStateConfigurationProviderLog.GetRecordFailed(_logger, userId, key,
                    new InvalidOperationException(result.CurrentMessage))).ToNewResult<SessionStateRecord?>();
        }

        return GenericResult<SessionStateRecord?>.Success(result.Value?.FirstOrDefault());
    }

    /// <summary>
    /// Queries all session state keys for a user.
    /// </summary>
    /// <param name="userId">The parsed user GUID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>All records for the user (caller extracts keys).</returns>
    public virtual async Task<IGenericResult<IReadOnlyList<SessionStateRecord>>> GetAllRecords(
        Guid userId, CancellationToken cancellationToken = default)
    {
        SessionStateConfigurationProviderLog.GetKeysTrace(_logger, userId);

        var command = Query.From<SessionStateRecord>(DataStoreName, PathName, ContainerName)
            .Where(r => r.UserId).Equal(userId)
            .Build();

        var result = await Gateway().Execute<IEnumerable<SessionStateRecord>>(command, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            return GenericResult.Caused(
                result,
                SessionStateConfigurationProviderLog.GetKeysFailed(_logger, userId,
                    new InvalidOperationException(result.CurrentMessage))).ToNewResult<IReadOnlyList<SessionStateRecord>>();
        }

        return GenericResult<IReadOnlyList<SessionStateRecord>>.Success(
            result.Value?.ToList() ?? []);
    }

    /// <summary>
    /// Inserts a new session state record.
    /// </summary>
    /// <param name="record">The record to insert (Id must be set by caller).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success or a failure result.</returns>
    public virtual async Task<IGenericResult> Insert(
        SessionStateRecord record, CancellationToken cancellationToken = default)
    {
        SessionStateConfigurationProviderLog.UpsertTrace(_logger, record.UserId, record.StateKey);

        var command = CmdBuilders.Insert.Into<SessionStateRecord>(ContainerName)
            .DataStore(DataStoreName).Path(PathName)
            .Value(record);

        var result = await Gateway().Execute<int>(command, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            return GenericResult.Caused(
                result,
                SessionStateConfigurationProviderLog.InsertFailed(_logger, record.UserId, record.StateKey,
                    new InvalidOperationException(result.CurrentMessage)));
        }

        SessionStateConfigurationProviderLog.UpsertSaved(_logger, record.UserId, record.StateKey);
        return GenericResult.Success();
    }

    /// <summary>
    /// Updates an existing session state record's value and timestamp.
    /// </summary>
    /// <param name="userId">The user GUID to match.</param>
    /// <param name="key">The state key to match.</param>
    /// <param name="update">The partial record containing the updated fields.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success or a failure result.</returns>
    public virtual async Task<IGenericResult> Update(
        Guid userId, string key, SessionStateUpdateRecord update,
        CancellationToken cancellationToken = default)
    {
        SessionStateConfigurationProviderLog.UpsertTrace(_logger, userId, key);

        var command = CmdBuilders.Update.In<SessionStateUpdateRecord>(ContainerName)
            .DataStore(DataStoreName).Path(PathName)
            .Where(nameof(SessionStateRecord.UserId), userId)
            .Where(nameof(SessionStateRecord.StateKey), key)
            .Value(update);

        var result = await Gateway().Execute<int>(command, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            return GenericResult.Caused(
                result,
                SessionStateConfigurationProviderLog.UpdateFailed(_logger, userId, key,
                    new InvalidOperationException(result.CurrentMessage)));
        }

        SessionStateConfigurationProviderLog.UpsertSaved(_logger, userId, key);
        return GenericResult.Success();
    }

    /// <summary>
    /// Deletes a single session state record by user and key.
    /// </summary>
    /// <param name="userId">The user GUID to match.</param>
    /// <param name="key">The state key to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success or a failure result.</returns>
    public virtual async Task<IGenericResult> Delete(
        Guid userId, string key, CancellationToken cancellationToken = default)
    {
        SessionStateConfigurationProviderLog.DeleteTrace(_logger, userId, key);

        var command = CmdBuilders.Delete.From(ContainerName)
            .DataStore(DataStoreName).Path(PathName)
            .Where(nameof(SessionStateRecord.UserId), userId)
            .Where(nameof(SessionStateRecord.StateKey), key)
            .Build();

        var result = await Gateway().Execute<int>(command, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            return GenericResult.Caused(
                result,
                SessionStateConfigurationProviderLog.DeleteFailed(_logger, userId, key,
                    new InvalidOperationException(result.CurrentMessage)));
        }

        SessionStateConfigurationProviderLog.DeleteDone(_logger, userId, key);
        return GenericResult.Success();
    }

    /// <summary>
    /// Deletes all session state records for a user.
    /// </summary>
    /// <param name="userId">The user GUID whose state to clear.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success or a failure result.</returns>
    public virtual async Task<IGenericResult> DeleteAll(
        Guid userId, CancellationToken cancellationToken = default)
    {
        SessionStateConfigurationProviderLog.ClearAllTrace(_logger, userId);

        var command = CmdBuilders.Delete.From(ContainerName)
            .DataStore(DataStoreName).Path(PathName)
            .Where(nameof(SessionStateRecord.UserId), userId)
            .Build();

        var result = await Gateway().Execute<int>(command, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            return GenericResult.Caused(
                result,
                SessionStateConfigurationProviderLog.ClearAllFailed(_logger, userId,
                    new InvalidOperationException(result.CurrentMessage)));
        }

        SessionStateConfigurationProviderLog.ClearAllDone(_logger, userId);
        return GenericResult.Success();
    }
}
