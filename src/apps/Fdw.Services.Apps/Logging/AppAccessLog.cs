using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Logging;

/// <summary>Messages of who has which app (FDW-9996).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("APPS")]
public static partial class AppAccessLog<T>
{
    /// <summary>An app was switched on for a tenant.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11320, Level = LogLevel.Information, Message = "The app '{app}' was switched on for the tenant '{tenantId}'")]
    public static partial IGenericMessage TenantGivenApp(ILogger<T> logger, string app, Guid tenantId);

    /// <summary>An app was switched off for a tenant.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11321, Level = LogLevel.Information, Message = "The app '{app}' was switched off for the tenant '{tenantId}'")]
    public static partial IGenericMessage TenantLostApp(ILogger<T> logger, string app, Guid tenantId);

    /// <summary>There is no such app, or the caller cannot see it.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app's name or slug, as the caller gave it.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31320, Level = LogLevel.Warning, Message = "There is no app '{app}'",
        ClientMessage = "There is no app '{app}'")]
    public static partial IGenericMessage AppNotFound(ILogger<T> logger, string app);

    /// <summary>An app was switched on again for an organization.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11322, Level = LogLevel.Information, Message = "The app '{app}' was switched on for the organization '{organizationId}'")]
    public static partial IGenericMessage OrganizationGivenApp(ILogger<T> logger, string app, Guid organizationId);

    /// <summary>An app was switched off for an organization.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11323, Level = LogLevel.Information, Message = "The app '{app}' was switched off for the organization '{organizationId}'")]
    public static partial IGenericMessage OrganizationLostApp(ILogger<T> logger, string app, Guid organizationId);

    /// <summary>An app was not switched for an organization because its tenant does not have the app.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="tenantId">The organization's tenant.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41320, Level = LogLevel.Warning, Message = "The app '{app}' was not switched for the organization '{organizationId}': its tenant '{tenantId}' does not have the app",
        ClientMessage = "The app '{app}' was not switched for the organization: the organization's tenant does not have the app. Have the app switched on for the tenant first")]
    public static partial IGenericMessage TenantLacksApp(ILogger<T> logger, string app, Guid organizationId, Guid tenantId);

    /// <summary>The apps of a person were asked for and nobody is signed in to a tenant.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 51320, Level = LogLevel.Warning, Message = "The apps of a person were not read: nobody is signed in to a tenant",
        ClientMessage = "Sign in to a tenant to read the apps of a person")]
    public static partial IGenericMessage CallerRequired(ILogger<T> logger);

    /// <summary>A thing was put in an app.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the thing is.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="app">The app.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11330, Level = LogLevel.Information, Message = "The {kind} '{name}' was put in the app '{app}' of the tenant '{tenantId}'")]
    public static partial IGenericMessage PutInApp(ILogger<T> logger, string kind, string name, string app, Guid tenantId);

    /// <summary>A thing was taken out of an app.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the thing is.</param>
    /// <param name="name">The thing's name.</param>
    /// <param name="app">The app.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11331, Level = LogLevel.Information, Message = "The {kind} '{name}' was taken out of the app '{app}' of the tenant '{tenantId}'")]
    public static partial IGenericMessage TakenOutOfApp(ILogger<T> logger, string kind, string name, string app, Guid tenantId);

    /// <summary>A thing that is being deleted is taken out of every app.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the thing is.</param>
    /// <param name="name">The thing's name.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11332, Level = LogLevel.Trace, Message = "The {kind} '{name}' is deleted and is taken out of every app")]
    public static partial IGenericMessage Releasing(ILogger<T> logger, string kind, string name);

    /// <summary>A thing was not put in an app because the tenant does not have the app.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41330, Level = LogLevel.Warning, Message = "Nothing was put in the app '{app}': the tenant '{tenantId}' does not have the app",
        ClientMessage = "Nothing was put in the app '{app}': your tenant does not have the app. Have the app switched on for your tenant first")]
    public static partial IGenericMessage TenantLacksAppForThing(ILogger<T> logger, string app, Guid tenantId);

    /// <summary>The things in an app, or the apps of a thing, were asked for and nobody is signed in to a tenant.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 51330, Level = LogLevel.Warning, Message = "The things in an app were not read or changed: nobody is signed in to a tenant",
        ClientMessage = "Sign in to a tenant to read or change the things in an app")]
    public static partial IGenericMessage TenantRequired(ILogger<T> logger);
}
