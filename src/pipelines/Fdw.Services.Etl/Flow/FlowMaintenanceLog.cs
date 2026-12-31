using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// MessageLogging for the maintenance steps of a pipeline (FDW-10373).
/// EventIds: 11100-11101, 61100, 71100.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("FLOW")]
public static partial class FlowMaintenanceLog<T>
{
    /// <summary>Logs one batch of a purge.</summary>
    [MessageLogging(EventId = 11100, Level = LogLevel.Debug,
        Message = "Flow step '{step}' deleted {rows} row(s) in one batch on data store '{dataStore}'")]
    public static partial IGenericMessage BatchDeleted(ILogger<T> logger, string step, string dataStore, long rows);

    /// <summary>Logs a maintenance step that ended.</summary>
    [MessageLogging(EventId = 11101, Level = LogLevel.Information,
        Message = "Flow step '{step}' ran {command} on data store '{dataStore}': {actions} action(s), {rows} row(s) deleted")]
    public static partial IGenericMessage Finished(ILogger<T> logger, string step, string command, string dataStore, int actions, long rows);

    /// <summary>Logs a maintenance step whose kind declares no usable default for a tuning value the step does not have.</summary>
    [MessageLogging(EventId = 61100, Level = LogLevel.Error,
        Message = "Flow step '{step}' has no {field}, and its kind '{kind}' declares no whole number as the default", ClientMessage = "Flow step '{step}' has no {field}, and its kind '{kind}' declares no whole number as the default")]
    public static partial IGenericMessage DefaultNotDeclared(ILogger<T> logger, string step, string kind, string field);

    /// <summary>Logs a maintenance step whose command failed.</summary>
    [MessageLogging(EventId = 71100, Level = LogLevel.Error,
        Message = "Flow step '{step}' could not run {command} on data store '{dataStore}', after it had deleted {rows} row(s): {reason}", ClientMessage = "Flow step '{step}' could not run {command} on data store '{dataStore}', after it had deleted {rows} row(s)")]
    public static partial IGenericMessage Failed(ILogger<T> logger, string step, string command, string dataStore, long rows, string? reason);
}
