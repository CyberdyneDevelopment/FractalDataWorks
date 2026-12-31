using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Logging;

/// <summary>Messages of the app domain (FDW-9993).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("APPS")]
public static partial class AppLog<T>
{
    /// <summary>The app types collection registered the app domain provider.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="types">The app types it is given at the host's start.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11301, Level = LogLevel.Information, Message = "Registered the app domain provider for the app types: {types}")]
    public static partial IGenericMessage DomainProviderRegistered(ILogger<T> logger, string types);

    /// <summary>No other app has the slug of an app about to be written.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="slug">The slug.</param>
    /// <param name="app">The app about to be written.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11302, Level = LogLevel.Trace, Message = "The slug '{slug}' is free for the app '{app}'")]
    public static partial IGenericMessage SlugFree(ILogger<T> logger, string slug, string app);

    /// <summary>An app was not written because another app has its slug.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app that was not written.</param>
    /// <param name="slug">The slug.</param>
    /// <param name="holder">The app that has the slug.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41301, Level = LogLevel.Warning,
        Message = "The app '{app}' was not written: the app '{holder}' has the slug '{slug}'. Choose another slug, or change that app's first",
        ClientMessage = "The app '{app}' was not written: the app '{holder}' has the slug '{slug}'. Choose another slug, or change that app's first")]
    public static partial IGenericMessage SlugTaken(ILogger<T> logger, string app, string slug, string holder);

    /// <summary>An app was not written because its name is another app's slug, or its slug another app's name, so one text would find both.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="app">The app that was not written.</param>
    /// <param name="text">The text that would find both.</param>
    /// <param name="holder">The app it finds now.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 41302, Level = LogLevel.Warning,
        Message = "The app '{app}' was not written: an app is found by its name or its slug, and '{text}' already finds the app '{holder}'. Choose another name or slug",
        ClientMessage = "The app '{app}' was not written: an app is found by its name or its slug, and '{text}' already finds the app '{holder}'. Choose another name or slug")]
    public static partial IGenericMessage NameOrSlugFindsAnother(ILogger<T> logger, string app, string text, string holder);
}
