using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using CmdBuilders = Fdw.Commands.Data.Extensions;
using Fdw.Messages;

namespace Fdw.Services.Notifications.Services;

/// <summary>
/// DataGateway-backed user notification preference service over
/// <c>notify.UserNotificationPreference</c>.
/// </summary>
/// <remarks>
/// notify.UserNotificationPreference is plain application data inside the already-loaded
/// ConfigurationDb, so access goes through the standard <see cref="IDataGateway"/> path
/// (no bootstrap cycle), mirroring <c>SqlUserPreferenceService</c>.
/// </remarks>
public sealed class SqlUserNotificationPreferenceService : IUserNotificationPreferenceService
{
    private static string DataStoreName => PlatformConnection.Name;
    private const string PathName = "notify";
    private const string ContainerName = "UserNotificationPreference";
    private const string SystemActor = "system";

    private readonly IConfigurationGatewayProvider _configurationGateways;
    private readonly ILogger<SqlUserNotificationPreferenceService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SqlUserNotificationPreferenceService"/> class.
    /// </summary>
    public SqlUserNotificationPreferenceService(
        IConfigurationGatewayProvider configurationGateways,
        ILogger<SqlUserNotificationPreferenceService>? logger = null)
    {
        _configurationGateways = configurationGateways;
        _logger = logger ?? NullLogger<SqlUserNotificationPreferenceService>.Instance;
    }

    // The platform's own rows are read through the configuration gateway onto that store, never the request-facing
    // Main gateway (FDW-1068): Main runs whatever data store a request names, and these rows are not a request's to name.
    private IDataGateway Gateway
    {
        get
        {
            var found = _configurationGateways.Get(DataStoreName);
            return found.HasSucceeded(out var foundValue) && foundValue is { } gateway
                ? gateway
                : throw new InvalidOperationException(
                    $"No configuration gateway is available for connection '{DataStoreName}'. It must be declared in the host's configurationSchema.json. Reason: {found.NoValueReason().Message}",
                    new UnsuccessfulResultException(found.PassUp()));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<NotificationPreference>>> GetPreferences(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.LoadingPreferences(_logger, userId);

        try
        {
            var current = await QueryCurrent(userId, cancellationToken).ConfigureAwait(false);
            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (current.IsCancelled)
            {
                return current.PassUp<IReadOnlyList<NotificationPreference>>();
            }

            if (!current.HasSucceeded(out var currentValue))
            {
                return current.Caused(UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.QueryFailed(
                        _logger,
                        new UnsuccessfulResultException(current.WithoutValue()),
                        userId)).PassUp<IReadOnlyList<NotificationPreference>>();
            }

            return Result<IReadOnlyList<NotificationPreference>>.Succeeded(Project(currentValue));
        }
        // A cancel of the caller's own token is returned as a cancel, not thrown at the caller (FDW-6066). One the caller did not ask for
        // is a failed query, below.
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Cancelled.From(UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.PreferencesCancelled(_logger, userId));
        }
        catch (Exception ex)
        {
            return Failure.From(UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.QueryFailed(_logger, ex, userId));
        }
    }
    // The update of one existing preference row: only the fields this change sets. The record states no others, and writing it whole set the user,
    // type, channel and the rest of the row to their defaults (FDW-8698).
    private static DataGatewayCall UpdateCommand(UserNotificationPreferenceConfiguration row, NotificationPreference preference, DateTimeOffset now)
        => CmdBuilders.Update.In<UserNotificationPreferenceConfiguration>(ContainerName)
            .DataStore(DataStoreName).Path(PathName)
            .Where(nameof(UserNotificationPreferenceConfiguration.UserId), row.UserId)
            .Where(nameof(UserNotificationPreferenceConfiguration.NotificationType), row.NotificationType)
            .Where(nameof(UserNotificationPreferenceConfiguration.Channel), row.Channel)
            .Where(nameof(UserNotificationPreferenceConfiguration.IsCurrent), true)
            .Sets(
                nameof(UserNotificationPreferenceConfiguration.IsEnabled),
                nameof(UserNotificationPreferenceConfiguration.ModifyDate),
                nameof(UserNotificationPreferenceConfiguration.ModifyBy))
            .Value(new UserNotificationPreferenceConfiguration
            {
                IsEnabled = preference.IsEnabled,
                ModifyDate = now,
                ModifyBy = SystemActor,
            });


    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<NotificationPreference>>> SavePreferences(
        Guid userId,
        IReadOnlyList<NotificationPreference> preferences,
        CancellationToken cancellationToken = default)
    {
        UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.SavingPreferences(_logger, preferences.Count, userId);

        try
        {
            var existingResult = await QueryCurrent(userId, cancellationToken).ConfigureAwait(false);
            if (existingResult.IsFailure)
            {
                return existingResult.Caused(UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.QueryFailed(
                        _logger,
                        new UnsuccessfulResultException(existingResult.WithoutValue()),
                        userId)).PassUp<IReadOnlyList<NotificationPreference>>();
            }

            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure above (FDW-6830).
            if (!existingResult.HasSucceeded(out var existingResultValue) || existingResultValue is null)
            {
                return existingResult.PassUp<IReadOnlyList<NotificationPreference>>();
            }

            var existing = existingResultValue
                .ToDictionary(r => Key(r.NotificationType, r.Channel), StringComparer.OrdinalIgnoreCase);

            var now = DateTimeOffset.UtcNow;

            foreach (var preference in preferences)
            {
                if (existing.TryGetValue(Key(preference.NotificationType, preference.Channel), out var row))
                {
                    var updateResult = await Gateway.Execute<int>(UpdateCommand(row, preference, now), cancellationToken).ConfigureAwait(false);
                    // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
                    if (updateResult.IsCancelled)
                    {
                        return updateResult.PassUp<IReadOnlyList<NotificationPreference>>();
                    }

                    if (updateResult.IsFailure)
                    {
                        return Fail(updateResult.WithoutValue(), preference, userId);
                    }
                }
                else
                {
                    var insertCommand = CmdBuilders.Insert.Into<UserNotificationPreferenceConfiguration>(ContainerName)
                        .DataStore(DataStoreName).Path(PathName)
                        .Value(new UserNotificationPreferenceConfiguration
                        {
                            UserId = userId,
                            NotificationType = preference.NotificationType,
                            Channel = preference.Channel,
                            IsEnabled = preference.IsEnabled,
                            IsCurrent = true,
                            IsDeleted = false,
                            CreateDate = now,
                            CreateBy = SystemActor,
                            ModifyDate = now,
                            ModifyBy = SystemActor,
                        });

                    var insertResult = await Gateway.Execute<int>(insertCommand, cancellationToken).ConfigureAwait(false);
                    // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
                    if (insertResult.IsCancelled)
                    {
                        return insertResult.PassUp<IReadOnlyList<NotificationPreference>>();
                    }

                    if (insertResult.IsFailure)
                    {
                        return Fail(insertResult.WithoutValue(), preference, userId);
                    }
                }
            }

            UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.PreferencesPersisted(_logger, preferences.Count, userId);

            return await GetPreferences(userId, cancellationToken).ConfigureAwait(false);
        }
        // A cancel of the caller's own token is returned as a cancel, not thrown at the caller (FDW-6066). One the caller did not ask for
        // is a failed query, below.
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Cancelled.From(UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.PreferencesCancelled(_logger, userId));
        }
        catch (Exception ex)
        {
            return Failure.From(UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.QueryFailed(_logger, ex, userId));
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IEnumerable<UserNotificationPreferenceConfiguration>>> QueryCurrent(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var command = Query.From<UserNotificationPreferenceConfiguration>(DataStoreName, PathName, ContainerName)
            .Where(r => r.UserId).Equal(userId)
            .Where(r => r.IsCurrent).Equal(true)
            .Where(r => r.IsDeleted).Equal(false)
            .Build();

        return Gateway.Execute<IEnumerable<UserNotificationPreferenceConfiguration>>(command, cancellationToken);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IReadOnlyList<NotificationPreference>> Fail(
        Result refusal,
        NotificationPreference preference,
        Guid userId)
    {
        return refusal.Caused(UserNotificationPreferenceLog<SqlUserNotificationPreferenceService>.SaveFailed(
                _logger,
                new UnsuccessfulResultException(refusal),
                preference.NotificationType,
                preference.Channel,
                userId)).PassUp<IReadOnlyList<NotificationPreference>>();
    }

    private static List<NotificationPreference> Project(
        IEnumerable<UserNotificationPreferenceConfiguration>? rows)
    {
        return (rows ?? [])
            .Select(r => new NotificationPreference
            {
                NotificationType = r.NotificationType,
                Channel = r.Channel,
                IsEnabled = r.IsEnabled,
            })
            .ToList();
    }

    private static string Key(string notificationType, string channel) => $"{notificationType}\0{channel}";
}
