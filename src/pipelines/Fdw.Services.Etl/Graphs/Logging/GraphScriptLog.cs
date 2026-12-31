using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs.Logging;

/// <summary>
/// MessageLogging for the reading of a graph's SQL steps (FDW-5457): the refusals of a save whose script does not parse or names what its data
/// store does not hold, the warnings of what it cannot judge, and what the lineage does with a stored script it cannot read. Every refusal and
/// warning is logged and returned; a warning does not stop a save.
/// EventId range: 21440–21446, 21449; log lines 11884–11885 (band 1).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class GraphScriptLog<T>
{
    /// <summary>Logs a script that does not parse.</summary>
    [MessageLogging(EventId = 21440, Level = LogLevel.Error,
        Message = "The script of component '{component}' on data store '{dataStore}' does not parse: {errors}", ClientMessage = "The script of component '{component}' on data store '{dataStore}' does not parse")]
    public static partial IGenericMessage ScriptNotParsed(ILogger<T> logger, string component, string dataStore, string errors);

    /// <summary>Logs a script that names a table its data store does not hold.</summary>
    [MessageLogging(EventId = 21441, Level = LogLevel.Error,
        Message = "The script of component '{component}' names '{name}', which data store '{dataStore}' does not hold", ClientMessage = "The script of component '{component}' names '{name}', which data store '{dataStore}' does not hold")]
    public static partial IGenericMessage ScriptObjectMissing(ILogger<T> logger, string component, string name, string dataStore);

    /// <summary>Logs a script that names a table with no path, which more than one path of its data store holds.</summary>
    [MessageLogging(EventId = 21442, Level = LogLevel.Error,
        Message = "The script of component '{component}' names '{name}' with no schema, and data store '{dataStore}' holds one in each of {paths}; name the schema", ClientMessage = "The script of component '{component}' names '{name}' with no schema, and data store '{dataStore}' holds one in each of {paths}; name the schema")]
    public static partial IGenericMessage ScriptObjectAmbiguous(ILogger<T> logger, string component, string name, string dataStore, string paths);

    /// <summary>Logs a script whose data store cannot be read.</summary>
    [MessageLogging(EventId = 21443, Level = LogLevel.Error,
        Message = "The script of component '{component}' runs on data store '{dataStore}', which cannot be read: {reason}", ClientMessage = "The script of component '{component}' runs on data store '{dataStore}', which cannot be read")]
    public static partial IGenericMessage ScriptStoreNotRead(ILogger<T> logger, string component, string dataStore, string reason);

    /// <summary>Warns of a script on a data store whose kind has no script reader on this host: it is saved, not checked, and draws no lineage.</summary>
    [MessageLogging(EventId = 21444, Level = LogLevel.Warning,
        Message = "The script of component '{component}' runs on data store '{dataStore}' of kind '{kind}', whose scripts this host cannot read; its tables are not checked and draw no lineage", ClientMessage = "The script of component '{component}' runs on data store '{dataStore}' of kind '{kind}', whose scripts this host cannot read; its tables are not checked and draw no lineage")]
    public static partial IGenericMessage ScriptLanguageNotRead(ILogger<T> logger, string component, string dataStore, string kind);

    /// <summary>Warns of a script that names objects in another database or server: they are legal references the store's catalogue cannot hold, so they are not checked and draw no lineage.</summary>
    [MessageLogging(EventId = 21445, Level = LogLevel.Warning,
        Message = "The script of component '{component}' names {names}, which are outside data store '{dataStore}'; they are not checked and draw no lineage", ClientMessage = "The script of component '{component}' names {names}, which are outside data store '{dataStore}'; they are not checked and draw no lineage")]
    public static partial IGenericMessage ScriptNamesOutsideStore(ILogger<T> logger, string component, string names, string dataStore);

    /// <summary>Logs a stored script the lineage cannot read: it draws no line, and the pipeline is read as it is.</summary>
    [MessageLogging(EventId = 21446, Level = LogLevel.Warning,
        Message = "Pipeline '{pipeline}' component '{component}': its script draws no lineage because {reason}", ClientMessage = "Pipeline '{pipeline}' component '{component}': its script draws no lineage")]
    public static partial IGenericMessage ScriptNotDrawn(ILogger<T> logger, string pipeline, string component, string? reason);

    /// <summary>Logs the names of a script that are given at run time, which nothing judges before the run.</summary>
    [MessageLogging(EventId = 11884, Level = LogLevel.Debug,
        Message = "The script of component '{component}' on data store '{dataStore}' names {names} with a part given at run time; they are judged when it runs")]
    public static partial IGenericMessage ScriptNamesAtRunTime(ILogger<T> logger, string component, string dataStore, string names);

    /// <summary>Warns of a script on a data store that has no cataloged containers: its tables cannot be checked until the store is discovered.</summary>
    [MessageLogging(EventId = 21449, Level = LogLevel.Warning,
        Message = "Data store '{dataStore}' has no catalog (it has not been discovered), so the tables of the script of component '{component}' are not checked", ClientMessage = "Data store '{dataStore}' has no catalog (it has not been discovered), so the tables of the script of component '{component}' are not checked")]
    public static partial IGenericMessage ScriptStoreNotCatalogued(ILogger<T> logger, string dataStore, string component);

    /// <summary>Logs a script whose data store is a parameter, so its names are judged when it runs.</summary>
    [MessageLogging(EventId = 11885, Level = LogLevel.Debug,
        Message = "The script of component '{component}' runs on the data store '{dataStore}' given at run time; its names are judged when it runs")]
    public static partial IGenericMessage ScriptStoreAtRunTime(ILogger<T> logger, string component, string dataStore);
}
