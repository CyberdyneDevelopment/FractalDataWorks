using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.Http.Authentication.Logging;

/// <summary>
/// MessageLogging for API client endpoint resolution.
/// EventId range: 60100-60109 (category 6 — Configuration / Setup).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("AUTHENTICATION2")]
public static partial class ApiEndpointLog<T>
{
    /// <summary>
    /// Reports that a client was resolved but the host declares no endpoint for it, naming every key
    /// that would satisfy it.
    /// </summary>
    [MessageLogging(
        EventId = 60100,
        Level = LogLevel.Error,
        Message = "No endpoint is configured for API client '{clientName}', so its requests cannot be sent. Configure the client, or the HTTP connection named '{clientName}', in the configuration store.")]
    public static partial IGenericMessage EndpointNotDeclared(ILogger<T> logger, string clientName);

    /// <summary>
    /// Reports that a client's declared endpoint states a slot placeholder that cannot be filled, so the client has no base address (FDW-8433).
    /// </summary>
    [MessageLogging(
        EventId = 60101,
        Level = LogLevel.Error,
        Message = "The endpoint of API client '{clientName}' states a slot placeholder that cannot be filled, so its requests cannot be sent: {reason}")]
    public static partial IGenericMessage EndpointNotFilled(ILogger<T> logger, string clientName, string reason);

    /// <summary>
    /// Reports that a client was asked for over a connection the platform does not hold, so it cannot be sent anywhere.
    /// </summary>
    [MessageLogging(
        EventId = 60102,
        Level = LogLevel.Error,
        Message = "The platform has no connection named '{connectionName}', so no API client can be sent over it: {reason}")]
    public static partial IGenericMessage EndpointConnectionMissing(ILogger<T> logger, string connectionName, string reason);

    /// <summary>
    /// Reports that a client was asked for over a connection that is not an HTTP connection, so it states no address to send to.
    /// </summary>
    [MessageLogging(
        EventId = 60103,
        Level = LogLevel.Error,
        Message = "The connection '{connectionName}' is a {implementation} connection, not an Http connection, so no API client can be sent over it.")]
    public static partial IGenericMessage EndpointConnectionNotHttp(ILogger<T> logger, string connectionName, string implementation);

    /// <summary>
    /// Reports that a client's endpoint could not be read or filled, so the client has no base address (FDW-10710).
    /// </summary>
    [MessageLogging(
        EventId = 60104,
        Level = LogLevel.Error,
        Message = "The endpoint of API client '{clientName}' could not be read, so its requests cannot be sent: {reason}")]
    public static partial IGenericMessage EndpointNotRead(ILogger<T> logger, string clientName, string reason);
}
