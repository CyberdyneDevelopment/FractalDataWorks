using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Scripts;

/// <summary>
/// MessageLogging for running a stored or draft SQL script (FDW-1442).
/// EventId range: 20974; log lines 11006–11007 (band 1).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SCRIPTS")]
public static partial class ScriptLog<T>
{
    /// <summary>Logs a run of a script that is about to go to the data gateway.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information, Message = "Running {kind} script '{script}' on data store '{dataStore}' with {parameterCount} parameter(s)")]
    public static partial IGenericMessage RunStarted(ILogger<T> logger, string script, string kind, string dataStore, int parameterCount);

    /// <summary>Logs a run that finished.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information, Message = "Ran {kind} script '{script}' on data store '{dataStore}': {rows} row(s)")]
    public static partial IGenericMessage RunFinished(ILogger<T> logger, string script, string kind, string dataStore, int rows);

    /// <summary>Logs a run the data gateway refused or that failed.</summary>
    [MessageLogging(EventId = 20974, Level = LogLevel.Error, Message = "Script '{script}' failed on data store '{dataStore}': {reason}", ClientMessage = "Script '{script}' failed on data store '{dataStore}'")]
    public static partial IGenericMessage RunFailed(ILogger<T> logger, string script, string dataStore, string? reason);
}
