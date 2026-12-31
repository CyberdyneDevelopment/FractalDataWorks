using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Logging;

/// <summary>Messages of the decision how a join in memory matches text (FDW-8053).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("INMEMORYJOIN")]
public static partial class InMemoryJoinLog<T>
{
    /// <summary>Logs the value the policy resolved and where it came from.</summary>
    [MessageLogging(EventId = 22950, Level = LogLevel.Debug, Message = "A join in memory ignores case when it matches text: {value} (from {source})")]
    public static partial IGenericMessage Resolved(ILogger<T> logger, bool value, string source);

    /// <summary>Logs that the setting is stated by no settings row and declared by neither the option nor the host.</summary>
    [MessageLogging(EventId = 22951, Level = LogLevel.Error,
        Message = "Whether a join in memory ignores case is stated by no settings row and declared by neither the option nor the host, so the join was not run",
        ClientMessage = "The setting 'InMemoryJoinIgnoresCase' has no value and no declared default, so the join was not run")]
    public static partial IGenericMessage SettingNotDeclared(ILogger<T> logger);

    /// <summary>Logs that the setting could not be read, so the join was refused: the declared value never stands in for a failed read.</summary>
    [MessageLogging(EventId = 22952, Level = LogLevel.Error,
        Message = "The setting '{settingName}' could not be read, so the join was not run: {reason}",
        ClientMessage = "The setting '{settingName}' could not be read, so the join was not run")]
    public static partial IGenericMessage SettingUnread(ILogger<T> logger, string settingName, string reason);

    /// <summary>Logs that the setting in force states a value that is not a boolean, so the join was refused.</summary>
    [MessageLogging(EventId = 22953, Level = LogLevel.Error,
        Message = "The setting '{settingName}' states '{value}', which is neither true nor false, so the join was not run",
        ClientMessage = "The setting '{settingName}' states a value that is neither true nor false, so the join was not run")]
    public static partial IGenericMessage SettingNotBoolean(ILogger<T> logger, string settingName, string value);

    /// <summary>Logs that the read of the setting met a join that asks for the setting being read, so it was refused rather than read inside itself.</summary>
    [MessageLogging(EventId = 22955, Level = LogLevel.Error,
        Message = "Reading the setting '{settingName}' met a join on key texts that differ only in case, which asks for that setting; it is not read inside its own read, so the join was not run. Make the key texts of the settings store agree in case",
        ClientMessage = "The setting '{settingName}' could not be read, so the join was not run")]
    public static partial IGenericMessage ReadMetItsOwnJoin(ILogger<T> logger, string settingName);

    /// <summary>Logs that the setting has a domain record and no member row, so the join was refused: a broken row is not an unstated setting.</summary>
    [MessageLogging(EventId = 22956, Level = LogLevel.Error,
        Message = "The setting '{settingName}' has a settings record with no value row, so the join was not run",
        ClientMessage = "The setting '{settingName}' could not be read, so the join was not run")]
    public static partial IGenericMessage SettingRowIncomplete(ILogger<T> logger, string settingName);
}
