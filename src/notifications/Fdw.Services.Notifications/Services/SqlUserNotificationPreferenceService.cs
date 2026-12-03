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
    private IDataGateway Gateway => _configurationGateways.Get(DataStoreName) is { IsSuccess: true, Value: { } gateway }
        ? gateway
        : throw new InvalidOperationException(
            $"No configuration gateway is available for connection '{DataStoreName}'. It must be declared in the host's configurationSchema.json.");

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<NotificationPreference>>> GetPreferences(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        UserNotificationPreferenceLog.LoadingPreferences(_logger, userId);

        try
        {
            var current = await QueryCurrent(userId, cancellationToken).ConfigureAwait(false);
            if (!current.IsSuccess)
            {
                return GenericResult<IReadOnlyList<NotificationPreference>>.Failure(
                    UserNotificationPreferenceLog.QueryFailed(
                        _logger,
                        new InvalidOperationException(current.FailureReason().Message),
                        userId));
            }

            return GenericResult<IReadOnlyList<NotificationPreference>>.Success(Project(current.Value));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return GenericResult<IReadOnlyList<NotificationPreference>>.Failure(
                UserNotificationPreferenceLog.QueryFailed(_logger, ex, userId));
        }
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<NotificationPreference>>> SavePreferences(
        Guid userId,
        IReadOnlyList<NotificationPreference> preferences,
        CancellationToken cancellationToken = default)
    {
        UserNotificationPreferenceLog.SavingPreferences(_logger, preferences.Count, userId);

        try
        {
            var existingResult = await QueryCurrent(userId, cancellationToken).ConfigureAwait(false);
            if (!existingResult.IsSuccess)
            {
                return GenericResult<IReadOnlyList<NotificationPreference>>.Failure(
                    UserNotificationPreferenceLog.QueryFailed(
                        _logger,
                        new InvalidOperationException(existingResult.FailureReason().Message),
                        userId));
            }

            var existing = (existingResult.Value ?? [])
                .ToDictionary(r => Key(r.NotificationType, r.Channel), StringComparer.OrdinalIgnoreCase);

            var now = DateTimeOffset.UtcNow;

            foreach (var preference in preferences)
            {
                if (existing.TryGetValue(Key(preference.NotificationType, preference.Channel), out var row))
                {
                    var updateCommand = CmdBuilders.Update.In<UserNotificationPreferenceConfiguration>(ContainerName)
                        .DataStore(DataStoreName).Path(PathName)
                        .Where(nameof(UserNotificationPreferenceConfiguration.UserId), row.UserId)
                        .Where(nameof(UserNotificationPreferenceConfiguration.NotificationType), row.NotificationType)
                        .Where(nameof(UserNotificationPreferenceConfiguration.Channel), row.Channel)
                        .Where(nameof(UserNotificationPreferenceConfiguration.IsCurrent), true)
                        // Only the fields this change sets: the record below states no others, and writing it whole set the user, type, channel and the
                        // rest of the row to their defaults (FDW-8698).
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

                    var updateResult = await Gateway.Execute<int>(updateCommand, cancellationToken).ConfigureAwait(false);
                    if (!updateResult.IsSuccess)
                    {
                        return Fail(updateResult.FailureReason(), preference, userId);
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
                    if (!insertResult.IsSuccess)
                    {
                        return Fail(insertResult.FailureReason(), preference, userId);
                    }
                }
            }

            UserNotificationPreferenceLog.PreferencesPersisted(_logger, preferences.Count, userId);

            return await GetPreferences(userId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return GenericResult<IReadOnlyList<NotificationPreference>>.Failure(
                UserNotificationPreferenceLog.QueryFailed(_logger, ex, userId));
        }
    }

    private Task<IGenericResult<IEnumerable<UserNotificationPreferenceConfiguration>>> QueryCurrent(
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

    private IGenericResult<IReadOnlyList<NotificationPreference>> Fail(
        IGenericMessage reason,
        NotificationPreference preference,
        Guid userId)
    {
        return GenericResult<IReadOnlyList<NotificationPreference>>.Failure(
            UserNotificationPreferenceLog.SaveFailed(
                _logger,
                new InvalidOperationException(reason.Message),
                preference.NotificationType,
                preference.Channel,
                userId));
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
