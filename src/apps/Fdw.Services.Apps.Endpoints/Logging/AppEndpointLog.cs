using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints.Logging;

/// <summary>Messages of the app routes (FDW-9994).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("APPENDPOINTS")]
public static partial class AppEndpointLog<T>
{
    /// <summary>A request asks for one page of the apps.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="skip">How many apps the page passes over.</param>
    /// <param name="take">How many apps the page holds.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11310, Level = LogLevel.Trace, Message = "Listing the apps from {skip}, {take} at most")]
    public static partial IGenericMessage ListingApps(ILogger<T> logger, int skip, int take);

    /// <summary>An app was created.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <param name="appType">The app's type.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11311, Level = LogLevel.Information, Message = "Created the app '{app}' of type '{appType}'")]
    public static partial IGenericMessage AppCreated(ILogger<T> logger, string app, string appType);

    /// <summary>An app was changed.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11312, Level = LogLevel.Information, Message = "Changed the app '{app}'")]
    public static partial IGenericMessage AppChanged(ILogger<T> logger, string app);

    /// <summary>An app was deleted.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11313, Level = LogLevel.Information, Message = "Deleted the app '{app}'")]
    public static partial IGenericMessage AppDeleted(ILogger<T> logger, string app);

    /// <summary>An app was not created because its type is not one the platform has.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app that was not created.</param>
    /// <param name="appType">The type the request asks for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21310, Level = LogLevel.Warning,
        Message = "The app '{app}' was not created: '{appType}' is not an app type. GET /app-types lists the types",
        ClientMessage = "The app '{app}' was not created: '{appType}' is not an app type. GET /app-types lists the types")]
    public static partial IGenericMessage AppTypeUnknown(ILogger<T> logger, string app, string appType);

    /// <summary>An app was not switched because the request does not say whether to switch it on or off.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21311, Level = LogLevel.Warning, Message = "The app '{app}' was not switched: the request must state 'enabled' as true or false",
        ClientMessage = "The app '{app}' was not switched: the request must state 'enabled' as true or false")]
    public static partial IGenericMessage EnabledRequired(ILogger<T> logger, string app);

    /// <summary>A thing was not put in an app or taken out of it because the request does not say which (FDW-10001).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the thing is.</param>
    /// <param name="member">The thing.</param>
    /// <param name="app">The app.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 21312, Level = LogLevel.Warning,
        Message = "The {kind} '{member}' was not put in the app '{app}' or taken out of it: the request must state 'enabled' as true or false",
        ClientMessage = "The {kind} '{member}' was not put in the app '{app}' or taken out of it: the request must state 'enabled' as true or false")]
    public static partial IGenericMessage MemberEnabledRequired(ILogger<T> logger, string kind, string member, string app);

    /// <summary>The thing a request over its apps asks for is not there, or the caller cannot see it (FDW-10001).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="kind">What the thing is.</param>
    /// <param name="member">The thing the request asks for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31311, Level = LogLevel.Warning, Message = "The {kind} '{member}' was not found",
        ClientMessage = "The {kind} '{member}' was not found")]
    public static partial IGenericMessage MemberNotFound(ILogger<T> logger, string kind, string member);

    /// <summary>An app is not there, or the caller cannot see it.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app the request asks for.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 31310, Level = LogLevel.Warning, Message = "The app '{app}' was not found",
        ClientMessage = "The app '{app}' was not found")]
    public static partial IGenericMessage AppNotFound(ILogger<T> logger, string app);

    /// <summary>An app was switched but the switch could not be recorded in the administrative audit.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app.</param>
    /// <param name="itemId">Whose app it is.</param>
    /// <param name="reason">Why it could not be recorded.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 71310, Level = LogLevel.Error,
        Message = "The switch of the app '{app}' for '{itemId}' was made but could not be recorded in the administrative audit: {reason}",
        ClientMessage = "The switch of the app '{app}' was made but could not be recorded in the administrative audit")]
    public static partial IGenericMessage SwitchNotAudited(ILogger<T> logger, string app, string itemId, string? reason);
}
