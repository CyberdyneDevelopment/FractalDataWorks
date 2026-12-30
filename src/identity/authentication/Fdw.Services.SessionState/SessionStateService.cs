using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.SessionState.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.SessionState;

/// <summary>
/// Default implementation of <see cref="ISessionStateService"/> using
/// <see cref="SessionStateConfigurationProvider"/> for database-backed session state persistence
/// with JSON serialization.
/// </summary>
/// <remarks>
/// All ConfigurationDb access is delegated to <see cref="SessionStateConfigurationProvider"/>,
/// which is the sole owner of the gateway for the SessionState domain. This service contains
/// only orchestration logic (serialize → upsert, query → deserialize) with no direct gateway calls.
/// </remarks>
public sealed class SessionStateService : ISessionStateService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private readonly SessionStateConfigurationProvider _provider;
    private readonly ILogger<SessionStateService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionStateService"/> class.
    /// </summary>
    /// <param name="provider">Domain configuration provider owning all SessionState gateway access.</param>
    /// <param name="logger">The logger instance.</param>
    public SessionStateService(
        SessionStateConfigurationProvider provider,
        ILogger<SessionStateService>? logger = null)
    {
        _provider = provider;
        _logger = logger ?? NullLogger<SessionStateService>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> SaveState<T>(
        string userId,
        string key,
        T value,
        CancellationToken cancellationToken = default)
    {
        SessionStateLog<SessionStateService>.TraceSaveStateEntry(_logger);

        if (!TryParseUserId(userId, out var userGuid))
            return Failure.From(SessionStateLog<SessionStateService>.SaveStateFailed(_logger, userId, key, "Invalid userId — expected GUID"));

        try
        {
            var serializedValue = JsonSerializer.Serialize(value, SerializerOptions);
            var now = DateTimeOffset.UtcNow;

            var existingResult = await _provider.GetRecord(userGuid, key, cancellationToken).ConfigureAwait(false);

            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (existingResult.IsCancelled)
                return existingResult.PassUp<bool>();

            if (!existingResult.HasSucceeded(out var existing))
            {
                return existingResult.Caused(SessionStateLog<SessionStateService>.SaveStateFailed(_logger, userId, key, existingResult.FailureReason().Message)).PassUp<bool>();
            }

            Result operationResult;

            if (existing is not null)
            {
                operationResult = await _provider.Update(userGuid, key,
                    new SessionStateUpdateRecord { StateValue = serializedValue, UpdatedAt = now },
                    cancellationToken).ConfigureAwait(false);
            }
            else
            {
                operationResult = await _provider.Insert(
                    new SessionStateRecord
                    {
                        Id = Guid.CreateVersion7(),
                        UserId = userGuid,
                        StateKey = key,
                        StateValue = serializedValue,
                        CreatedAt = now,
                        UpdatedAt = now
                    },
                    cancellationToken).ConfigureAwait(false);
            }

            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (operationResult.IsCancelled)
                return operationResult.PassUp<bool>();

            if (operationResult.IsFailure)
            {
                return operationResult.Caused(SessionStateLog<SessionStateService>.SaveStateFailed(_logger, userId, key,
                        operationResult.FailureReason().Message)).PassUp<bool>();
            }

            SessionStateLog<SessionStateService>.StateSaved(_logger, userId, key);
            return Result<bool>.Succeeded(true);
        }
        catch (Exception ex)
        {
            return Failure.From(SessionStateLog<SessionStateService>.SaveStateFailed(_logger, userId, key, ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<T?>> GetState<T>(
        string userId,
        string key,
        CancellationToken cancellationToken = default)
    {
        SessionStateLog<SessionStateService>.TraceGetStateEntry(_logger);

        if (!TryParseUserId(userId, out var userGuid))
            return Failure.From(SessionStateLog<SessionStateService>.GetStateFailed(_logger, userId, key, "Invalid userId — expected GUID"));

        try
        {
            var recordResult = await _provider.GetRecord(userGuid, key, cancellationToken).ConfigureAwait(false);

            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (recordResult.IsCancelled)
                return recordResult.PassUp<T?>();

            if (!recordResult.HasSucceeded(out var recordResultValue))
            {
                return recordResult.Caused(SessionStateLog<SessionStateService>.GetStateFailed(_logger, userId, key,
                        recordResult.FailureReason().Message)).PassUp<T?>();
            }

            if (recordResultValue is null)
            {
                SessionStateLog<SessionStateService>.StateNotFound(_logger, userId, key);
                return Result<T?>.NoValue();
            }

            try
            {
                var value = JsonSerializer.Deserialize<T>(recordResultValue.StateValue, SerializerOptions);
                SessionStateLog<SessionStateService>.StateRetrieved(_logger, userId, key);
                return value is null ? Result<T?>.NoValue() : Result<T?>.Succeeded(value);
            }
            catch (JsonException ex)
            {
                return Failure.From(SessionStateLog<SessionStateService>.DeserializationFailed(_logger, userId, key, ex.Message));
            }
        }
        catch (Exception ex)
        {
            return Failure.From(SessionStateLog<SessionStateService>.GetStateFailed(_logger, userId, key, ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> DeleteState(
        string userId,
        string key,
        CancellationToken cancellationToken = default)
    {
        SessionStateLog<SessionStateService>.TraceDeleteStateEntry(_logger);

        if (!TryParseUserId(userId, out var userGuid))
            return Failure.From(SessionStateLog<SessionStateService>.DeleteStateFailed(_logger, userId, key, "Invalid userId — expected GUID"));

        try
        {
            var result = await _provider.Delete(userGuid, key, cancellationToken).ConfigureAwait(false);

            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (result.IsCancelled)
                return result.PassUp<bool>();

            if (result.IsFailure)
            {
                return result.Caused(SessionStateLog<SessionStateService>.DeleteStateFailed(_logger, userId, key,
                        result.FailureReason().Message)).PassUp<bool>();
            }

            SessionStateLog<SessionStateService>.StateDeleted(_logger, userId, key);
            return Result<bool>.Succeeded(true);
        }
        catch (Exception ex)
        {
            return Failure.From(SessionStateLog<SessionStateService>.DeleteStateFailed(_logger, userId, key, ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<string>>> GetAllKeys(
        string userId,
        CancellationToken cancellationToken = default)
    {
        SessionStateLog<SessionStateService>.TraceGetAllKeysEntry(_logger);

        if (!TryParseUserId(userId, out var userGuid))
            return Failure.From(SessionStateLog<SessionStateService>.GetAllKeysFailed(_logger, userId, "Invalid userId — expected GUID"));

        try
        {
            var result = await _provider.GetAllRecords(userGuid, cancellationToken).ConfigureAwait(false);

            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (result.IsCancelled)
                return result.PassUp<IReadOnlyList<string>>();

            if (!result.HasSucceeded(out var resultValue))
            {
                return result.Caused(SessionStateLog<SessionStateService>.GetAllKeysFailed(_logger, userId,
                        result.FailureReason().Message)).PassUp<IReadOnlyList<string>>();
            }

            var keys = resultValue!.Select(r => r.StateKey).ToList();
            SessionStateLog<SessionStateService>.AllKeysRetrieved(_logger, userId, keys.Count);
            return Result<IReadOnlyList<string>>.Succeeded(keys);
        }
        catch (Exception ex)
        {
            return Failure.From(SessionStateLog<SessionStateService>.GetAllKeysFailed(_logger, userId, ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> ClearAll(
        string userId,
        CancellationToken cancellationToken = default)
    {
        SessionStateLog<SessionStateService>.TraceClearAllEntry(_logger);

        if (!TryParseUserId(userId, out var userGuid))
            return Failure.From(SessionStateLog<SessionStateService>.ClearAllFailed(_logger, userId, "Invalid userId — expected GUID"));

        try
        {
            var result = await _provider.DeleteAll(userGuid, cancellationToken).ConfigureAwait(false);

            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (result.IsCancelled)
                return result.PassUp<bool>();

            if (result.IsFailure)
            {
                return result.Caused(SessionStateLog<SessionStateService>.ClearAllFailed(_logger, userId,
                        result.FailureReason().Message)).PassUp<bool>();
            }

            SessionStateLog<SessionStateService>.AllStateCleared(_logger, userId);
            return Result<bool>.Succeeded(true);
        }
        catch (Exception ex)
        {
            return Failure.From(SessionStateLog<SessionStateService>.ClearAllFailed(_logger, userId, ex.Message));
        }
    }

    private static bool TryParseUserId(string userId, out Guid parsed)
        => Guid.TryParse(userId, out parsed);
}
