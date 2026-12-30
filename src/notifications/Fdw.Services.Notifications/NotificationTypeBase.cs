using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Results;
using Fdw.Services.Settings;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Notifications;

/// <summary>
/// Base class for notification service type definitions.
/// Provides notification-specific metadata and typed provider support.
/// </summary>
/// <typeparam name="TService">The notification service interface type.</typeparam>
/// <typeparam name="TFactory">The factory type for creating service instances.</typeparam>
/// <typeparam name="TConfiguration">The configuration type for the service.</typeparam>
public abstract class NotificationTypeBase<TService, TFactory, TConfiguration>
    : ServiceTypeBase<TService, TFactory, TConfiguration>,
      INotificationType
    where TService : IPlatformNotification
    where TFactory : INotificationFactory<TService, TConfiguration>
    where TConfiguration : class, INotificationImplementationConfiguration
{
    private readonly string _channelName;

    /// <summary>
    /// Gets the notification channel this type handles.
    /// </summary>
    public INotificationChannel Channel => NotificationChannels.ByName(_channelName);

    /// <inheritdoc />
    public IReadOnlyList<NotificationSettingField> Settings { get; }

    /// <inheritdoc />
    /// <remarks>
    /// Why abstract and not a constructor argument: the collection's NotFound sentinel is generated and built with default
    /// constructor arguments, which cannot include a delegate; an abstract member is stubbed on the sentinel by the generator.
    /// </remarks>
    public abstract INotificationImplementationConfiguration NewConfiguration();

    /// <inheritdoc/>
    /// <remarks>
    /// Narrows to this type's own configuration and asks <see cref="DecideAddressesCalled"/>. A configuration of another type cannot be
    /// answered for, so it is refused rather than read as "calls nothing".
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IReadOnlyList<Uri>> AddressesCalled(INotificationImplementationConfiguration configuration, ILogger logger)
    {
        if (configuration is TConfiguration typed)
            return DecideAddressesCalled(typed, logger);

        return Failure.From(
            NotificationResultCodes.ByName("NotificationAddressUndetermined"),
            logger,
            ResultDetails.Create(
                "name", configuration.Name,
                "reason", $"its configuration is not a {typeof(TConfiguration).Name}, which notification type '{Name}' reads"));
    }

    /// <summary>
    /// Decides which addresses a channel of this type, configured as <paramref name="configuration"/>, would call.
    /// </summary>
    /// <param name="configuration">The channel's configuration, already this type's own.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The addresses, or a <c>NotificationAddressUndetermined</c> failure stating why they cannot be given.</returns>
    /// <remarks>
    /// Abstract so every type states it; a type that calls no address a caller states says so with an empty list (FDW-9245).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected abstract Result<IReadOnlyList<Uri>> DecideAddressesCalled(TConfiguration configuration, ILogger logger);

    /// <summary>
    /// Reads the address a channel states as an absolute http or https address: none when it states none, a
    /// <c>NotificationAddressUndetermined</c> failure when what it states is not one (FDW-9245).
    /// </summary>
    /// <param name="channelName">The channel's name, which the refusal states.</param>
    /// <param name="address">The address the channel states, or null or empty when it states none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The address as a one-element list, an empty list when none is stated, or the failure.</returns>
    /// <remarks>The refusal states the reason and never the address, which may carry a token.</remarks>
    [ReturnsResultCodes(21005)]
    protected static Result<IReadOnlyList<Uri>> HttpAddressCalled(string channelName, string? address, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(address))
            return Result<IReadOnlyList<Uri>>.Succeeded([]);

        if (Uri.TryCreate(address, UriKind.Absolute, out var parsed)
            && (string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) || string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
        {
            return Result<IReadOnlyList<Uri>>.Succeeded([parsed]);
        }

        return Failure.From(
            NotificationResultCodes.ByName("NotificationAddressUndetermined"),
            logger,
            ResultDetails.Create("name", channelName, "reason", "the address is not an absolute http or https address"));
    }

    /// <summary>
    /// Reads the e-mail server a channel states as the address <c>smtp://host:port</c> (FDW-9245).
    /// </summary>
    /// <param name="host">The e-mail server's host.</param>
    /// <param name="port">The e-mail server's port.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The address as a one-element list, or the coded <c>OutboundAddressNotAllowed</c> failure when the host and port do not form an address.</returns>
    [ReturnsResultCodes(20190, 91010)]
    protected static Result<IReadOnlyList<Uri>> SmtpAddressCalled(string? host, int port, ILogger logger)
    {
        var address = SmtpAddresses.Of(host, port, logger);
        return address.HasSucceeded(out var addressValue) && addressValue is not null
            ? Result<IReadOnlyList<Uri>>.Succeeded([addressValue])
            : address.PassUp<IReadOnlyList<Uri>>();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationTypeBase{TService, TFactory, TConfiguration}"/> class.
    /// </summary>
    /// <param name="name">The name of this notification type.</param>
    /// <param name="channelName">The name of the notification channel.</param>
    /// <param name="displayName">The display name for UI.</param>
    /// <param name="description">Description of the notification type.</param>
    /// <param name="settings">The settings a notification of this type needs beyond the ones every notification has.</param>
    /// <param name="defaultContainerName">The default container name for this notification type.</param>
    protected NotificationTypeBase(
        string name,
        string channelName,
        string displayName,
        string description,
        IReadOnlyList<NotificationSettingField> settings,
        string defaultContainerName = "")
        : base(
            name,
            $"Notifications:{name}",
            displayName,
            description,
            "Notifications",
            defaultDataStoreName: () => PlatformConnection.Name,
            defaultPathName: "notify",
            defaultContainerName: defaultContainerName)
    {
        _channelName = channelName;
        Settings = settings;
    }
}
