using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Logging;

/// <summary>Messages of the registration of what callers reach, which is read from the server settings (FDW-8429).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("OPERATIONS")]
public static partial class OperationsReachRegistrationLog<T>
{
    /// <summary>Logs that the host registered the operations service type but nothing registered the server settings it reads what callers reach from.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 61004, Level = LogLevel.Critical,
        Message = "The operations service type is registered but nothing registered IServerSettingConfigurationProvider, which it reads the settings that widen what a caller reaches from; register the Settings service type (Fdw.Services.Settings, SettingsServiceTypes); the host does not start",
        ClientMessage = "The operations service type needs the Settings service type to be registered, and it is not")]
    public static partial IGenericMessage ServerSettingsNotRegistered(ILogger<T> logger);
}
