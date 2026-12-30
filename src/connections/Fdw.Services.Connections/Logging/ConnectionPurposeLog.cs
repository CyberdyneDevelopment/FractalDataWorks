using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Logging;

/// <summary>MessageLogging for connections granted for a purpose (FDW-10801).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CONNECTIONS")]
public static partial class ConnectionPurposeLog<T>
{
    /// <summary>The host's schema declares the stored connections and not what they are granted for.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataStoreName">The configuration data store.</param>
    [MessageLogging(EventId = 60393, Level = LogLevel.Critical,
        Message = "configurationSchema.json declares conn.Connection in data store '{dataStoreName}' and not tenant.ConnectionGrantConfiguration, which holds what a connection is granted for; add the containers ConnectionGrant and ConnectionGrantConfiguration to the path 'tenant' of that data store, as the api host's file has them; the host does not start",
        ClientMessage = "configurationSchema.json does not declare tenant.ConnectionGrantConfiguration in data store '{dataStoreName}'")]
    public static partial IGenericMessage GrantsNotDeclared(ILogger<T> logger, string dataStoreName);

    /// <summary>The purposes of a connection could not be read, so it was refused.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="connection">The connection's name or Id.</param>
    /// <param name="reason">Why the read failed.</param>
    [MessageLogging(EventId = 90010, Level = LogLevel.Error, Message = "The purposes of connection {connection} could not be read, so it was refused: {reason}",
        ClientMessage = "The purposes of connection {connection} could not be read, so it was refused")]
    public static partial IGenericMessage ReadFailed(ILogger<T> logger, string connection, string reason);

    /// <summary>The platform's own data stores could not be read, so the connection was refused (FDW-10819).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="connection">The connection's Id.</param>
    /// <param name="reason">Why the read failed.</param>
    [MessageLogging(EventId = 90011, Level = LogLevel.Error, Message = "The data stores the platform keeps its own rows in could not be read, so connection {connection} was refused: {reason}",
        ClientMessage = "The data stores the platform keeps its own rows in could not be read, so connection {connection} was refused")]
    public static partial IGenericMessage OperationalStoresNotRead(ILogger<T> logger, string connection, string reason);

    /// <summary>The registered gate does not check the names that grants hold, so the name was refused (FDW-11041).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="connection">The name a connection was to take.</param>
    /// <param name="gate">The type of the registered gate.</param>
    [MessageLogging(EventId = 90012, Level = LogLevel.Error,
        Message = "No connection can take the name '{connection}': the registered IConnectionPurposeGate, {gate}, does not implement IConnectionNameGate, which checks the names that grants hold; register a gate that implements both",
        ClientMessage = "No connection can take the name '{connection}': this host cannot check whether a grant holds it")]
    public static partial IGenericMessage NamesNotChecked(ILogger<T> logger, string connection, string gate);
}
