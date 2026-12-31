using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.UI.Themes.Endpoints;

/// <summary>The coded messages the uithemes endpoints answer a refusal or a fault with: one per reason, each with the client text it shows (FDW-2335).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("UITHEMESANSWERS")]
public static partial class UIThemesAnswerLog<T>
{

    /// <summary>Logs that Theme was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30001, Level = LogLevel.Warning, Message = "Theme was not found, or is not visible to the caller", ClientMessage = "Theme was not found")]
    public static partial IGenericMessage UpdateThemeNotFound(ILogger<T> logger);

    /// <summary>Logs that a theme was asked for by a name no theme the caller can read holds (FDW-8232: the answer goes through the result mapper).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="themeName">The name that matched no theme.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 30002, Level = LogLevel.Warning,
        Message = "Theme '{themeName}' was not found, or is not visible to the caller",
        ClientMessage = "Theme '{themeName}' was not found")]
    public static partial IGenericMessage ThemeNotFound(ILogger<T> logger, string themeName);

    /// <summary>Logs that a theme was not created because a theme of that name exists (FDW-8232: a conflict with its own code, not a bare 409).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="themeName">The name already taken.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 40001, Level = LogLevel.Warning,
        Message = "Theme '{themeName}' was not created: a theme of that name exists",
        ClientMessage = "A theme named '{themeName}' already exists")]
    public static partial IGenericMessage ThemeNameTaken(ILogger<T> logger, string themeName);
}
