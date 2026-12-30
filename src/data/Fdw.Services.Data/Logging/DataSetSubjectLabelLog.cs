using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>MessageLogging for the label a workspace note's data set subject is given (FDW-8978).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataSetSubjectLabelLog<T>
{
    /// <summary>Logs that the data set's label source was registered with the workspace note labels.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11770, Level = LogLevel.Trace, Message = "The data service type registered the label source of a workspace note about a data set")]
    public static partial IGenericMessage Registered(ILogger<T> logger);

    /// <summary>Logs that the data store's label source was registered with the workspace labels (FDW-9321).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11771, Level = LogLevel.Trace, Message = "The data service type registered the label source of a workspace resource or note about a data store")]
    public static partial IGenericMessage DataStoreRegistered(ILogger<T> logger);

    /// <summary>Logs that the data view's label source was registered with the workspace labels (FDW-9321).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11772, Level = LogLevel.Trace, Message = "The data service type registered the label source of a workspace resource or note about a data view")]
    public static partial IGenericMessage DataViewRegistered(ILogger<T> logger);

    /// <summary>Logs that the connection's label source was registered with the workspace labels.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11773, Level = LogLevel.Trace, Message = "The data service type registered the label source of a workspace resource or note about a connection")]
    public static partial IGenericMessage ConnectionRegistered(ILogger<T> logger);
}
