using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// Source-generated logging methods for <see cref="DataSetResolver"/> (FDW-2390).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataSetResolverLog<T>
{
    /// <summary>Traces what a name resolved to.</summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Debug,
        Message = "Resolved '{name}' to a {kind}",
        TypeCode = new[] { 'D', 'A', 'T', 'A', 'S', 'E', 'T', 'R', 'E', 'S', 'O', 'L', 'V', 'E', 'R' })]
    public static partial IGenericMessage Resolved(ILogger<T> logger, string name, string kind);

    /// <summary>Refuses a variation whose data set no longer exists.</summary>
    [MessageLogging(EventId = 40000, Level = LogLevel.Error,
        Message = "The {kind} variation '{name}' varies the data set {dataSetId}, which no longer exists")]
    public static partial IGenericMessage RootMissing(ILogger<T> logger, string name, string kind, string dataSetId);

    /// <summary>Refuses a chain of views longer than the limit.</summary>
    [MessageLogging(EventId = 21806, Level = LogLevel.Error,
        Message = "The {kind} variation '{name}' has more than {limit} views in its chain, and a cut chain would drop a filter")]
    public static partial IGenericMessage ChainTooDeep(ILogger<T> logger, string name, string kind, int limit);

    /// <summary>Refuses a variation whose parent view no longer exists.</summary>
    [MessageLogging(EventId = 31577, Level = LogLevel.Error,
        Message = "The {kind} variation '{name}' narrows the view {parentId}, which no longer exists")]
    public static partial IGenericMessage ParentMissing(ILogger<T> logger, string name, string kind, string parentId);

    /// <summary>Error: resolving a data set needs its name; an empty name is refused.</summary>
    [MessageLogging(EventId = 21800, Level = LogLevel.Error,
        Message = "Resolving a data set needs its name, and the name given is empty")]
    public static partial IGenericMessage DataSetNameRequired(ILogger<T> logger);
}
