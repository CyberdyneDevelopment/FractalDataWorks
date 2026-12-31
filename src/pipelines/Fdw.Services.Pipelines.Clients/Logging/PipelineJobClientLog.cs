using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Clients.Logging;

/// <summary>
/// MessageLogging for the pipeline job clients and the PipelineJobDispatch row they default to.
/// EventId range: 27470-27479.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPELINECLIENTS")]
public static partial class PipelineJobClientLog<T>
{
    /// <summary>Reports that a job client was asked for over a connection with no name.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(
        EventId = 27470,
        Level = LogLevel.Error,
        Message = "A pipeline job client was asked for over a connection with no name, so its requests cannot be sent anywhere.", ClientMessage = "A pipeline job client was asked for over a connection with no name, so its requests cannot be sent anywhere.")]
    public static partial IGenericMessage ConnectionNameMissing(ILogger<T> logger);

    /// <summary>Reports the job client given over a connection and the address it sends to.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="connectionName">The connection the client is sent over.</param>
    /// <param name="address">The address the connection declares.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(
        EventId = 27471,
        Level = LogLevel.Debug,
        Message = "Pipeline job client over connection '{connectionName}' sends to {address}")]
    public static partial IGenericMessage ClientGiven(ILogger<T> logger, string connectionName, string address);

    /// <summary>Reports that the PipelineJobDispatch domain could not be read.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="reason">Why the read failed.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(
        EventId = 27472,
        Level = LogLevel.Error,
        Message = "The PipelineJobDispatch domain could not be read: {reason}. This host has no default connection for pipeline job requests.", ClientMessage = "The PipelineJobDispatch domain could not be read. This host has no default connection for pipeline job requests.")]
    public static partial IGenericMessage DispatchUnreadable(ILogger<T> logger, string reason);

    /// <summary>Reports that the PipelineJobDispatch domain does not hold exactly one current row.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="count">The number of current rows found.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(
        EventId = 27473,
        Level = LogLevel.Error,
        Message = "The PipelineJobDispatch domain holds {count} current row(s); exactly one is required. This host has no default connection for pipeline job requests.", ClientMessage = "The PipelineJobDispatch domain holds {count} current row(s); exactly one is required. This host has no default connection for pipeline job requests.")]
    public static partial IGenericMessage DispatchRowCount(ILogger<T> logger, int count);

    /// <summary>Reports the default connection this host's PipelineJobDispatch row names.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="connectionName">The connection the row names.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(
        EventId = 27474,
        Level = LogLevel.Debug,
        Message = "This host's PipelineJobDispatch row sends pipeline job requests to connection '{connectionName}' by default")]
    public static partial IGenericMessage DefaultConnectionRead(ILogger<T> logger, string connectionName);

    /// <summary>Reports that the default connection was asked for on a host with no server tier, which holds no PipelineJobDispatch row.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(
        EventId = 27475,
        Level = LogLevel.Error,
        Message = "This host declares no server connection, so it holds no PipelineJobDispatch row and has no default connection for pipeline job requests. Name the connection the request is sent over.", ClientMessage = "This host declares no server connection, so it holds no PipelineJobDispatch row and has no default connection for pipeline job requests. Name the connection the request is sent over.")]
    public static partial IGenericMessage DispatchNotOnThisHost(ILogger<T> logger);
}
