using Fdw.Configuration;
using System;
using System.Collections.Generic;
using Fdw.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Generic interface for notification service type definitions.
/// Defines the contract for notification service type implementations that integrate
/// with the service framework's dependency injection and configuration systems.
/// </summary>
/// <typeparam name="TService">The notification service interface type.</typeparam>
/// <typeparam name="TConfiguration">The configuration type for the notification service.</typeparam>
/// <typeparam name="TFactory">The factory type for creating notification service instances.</typeparam>
public interface INotificationType<TService, TConfiguration, TFactory>
    : IServiceType<Guid, TService, TFactory, TConfiguration>, INotificationType
    where TService : IGenericService
    where TConfiguration : IGenericConfiguration
    where TFactory : IServiceFactory<TService, TConfiguration>
{
    // Notification-specific methods and properties inherited from INotificationType
}

/// <summary>
/// Non-generic interface for notification service types.
/// Provides a common base for all notification types regardless of generic parameters.
/// </summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(60000, 69999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface INotificationType : IServiceType
{
    /// <summary>
    /// Gets the notification channel this type handles.
    /// </summary>
    INotificationChannel Channel { get; }

    /// <summary>Gets the name a person sees for this type.</summary>
    /// <remarks>Implemented by <c>TypeOptionBase.DisplayName</c>; declared here so callers holding the interface can show it.</remarks>
    string DisplayName { get; }

    /// <summary>Gets what this type is for, in a sentence.</summary>
    /// <remarks>Implemented by <c>TypeOptionBase.Description</c>; declared here so callers holding the interface can show it.</remarks>
    string Description { get; }

    /// <summary>
    /// Gets the settings a notification of this type needs beyond the ones every notification has.
    /// </summary>
    IReadOnlyList<NotificationSettingField> Settings { get; }

    /// <summary>
    /// Makes a configuration of this type with the defaults of the type, for a notification being made.
    /// </summary>
    /// <returns>A new configuration, not yet saved.</returns>
    INotificationImplementationConfiguration NewConfiguration();

    /// <summary>
    /// Reads the addresses a channel of this type, configured as <paramref name="configuration"/>, would call: the http or https addresses a
    /// caller stated (Teams, webhook) and the <c>smtp://host:port</c> address of an e-mail server, which the host calls from its own network
    /// position (FDW-9245).
    /// </summary>
    /// <param name="configuration">The channel's configuration.</param>
    /// <param name="logger">The logger a failure writes its line to.</param>
    /// <returns>
    /// The addresses, none for a type that calls no address a caller states, or a <c>NotificationAddressUndetermined</c> failure when the
    /// configuration does not say enough to decide: an address that is not absolute, or a configuration of another type.
    /// </returns>
    /// <remarks>
    /// The notification endpoints ask the platform administrator's list of allowed addresses about each one before they save a channel, and the
    /// client or connection the channel makes asks again where it connects. Each type states its answer; there is none it inherits by saying nothing.
    /// </remarks>
    Result<IReadOnlyList<Uri>> AddressesCalled(INotificationImplementationConfiguration configuration, ILogger logger);
}
