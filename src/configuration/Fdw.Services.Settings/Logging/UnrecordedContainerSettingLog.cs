using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Logging;

/// <summary>Messages of the decision whether a pipeline run may use a table that is not recorded (FDW-7988).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("UNRECORDEDUSE")]
public static partial class UnrecordedContainerSettingLog<T>
{
    /// <summary>Logs the value the policy resolved and where it came from.</summary>
    [MessageLogging(EventId = 12960, Level = LogLevel.Debug, Message = "A run may use a table that is not recorded: {value} (from {source})")]
    public static partial IGenericMessage Resolved(ILogger<T> logger, string value, string source);

    /// <summary>Logs that the setting could not be read, so the run was not started: the declared value never stands in for a failed read.</summary>
    [MessageLogging(EventId = 72961, Level = LogLevel.Error,
        Message = "The setting '{settingName}' could not be read, so whether a run may use a table that is not recorded is not known: {reason}",
        ClientMessage = "The setting '{settingName}' could not be read, so the run did not start")]
    public static partial IGenericMessage SettingUnread(ILogger<T> logger, string settingName, string reason);

    /// <summary>Logs that the setting in force states a value that is neither choice.</summary>
    [MessageLogging(EventId = 22962, Level = LogLevel.Error,
        Message = "The setting '{settingName}' states '{value}', which is neither '{allowed}' nor '{refused}', so the run did not start",
        ClientMessage = "The setting '{settingName}' states a value that is neither '{allowed}' nor '{refused}', so the run did not start")]
    public static partial IGenericMessage SettingUnknown(ILogger<T> logger, string settingName, string value, string allowed, string refused);

    /// <summary>Logs that the setting is stated by no settings row and declared by neither the option nor the host.</summary>
    [MessageLogging(EventId = 92963, Level = LogLevel.Error,
        Message = "The setting '{settingName}' is stated by no settings row and declared by neither the option nor the host, so the run did not start",
        ClientMessage = "The setting '{settingName}' has no value and no declared default, so the run did not start")]
    public static partial IGenericMessage SettingNotDeclared(ILogger<T> logger, string settingName);

    /// <summary>Logs that the setting has a settings record with no value row: a broken row is not a setting nobody stated.</summary>
    [MessageLogging(EventId = 62964, Level = LogLevel.Error,
        Message = "The setting '{settingName}' has a settings record with no value row, so the run did not start",
        ClientMessage = "The setting '{settingName}' could not be read, so the run did not start")]
    public static partial IGenericMessage SettingRowIncomplete(ILogger<T> logger, string settingName);
}
