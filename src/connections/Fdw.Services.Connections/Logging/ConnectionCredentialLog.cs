using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Logging;

/// <summary>Message logging for the credentials a connection needs.</summary>
[MessageLoggingTypeCode("CONNECTIONS")]
public static partial class ConnectionCredentialLog
{
    /// <summary>Logs that a connection was refused because a secret it requires has not been set.</summary>
    [MessageLogging(EventId = 120001, Level = LogLevel.Error,
        Message = "Connection '{connectionName}' cannot connect: no secret has been set for [{missing}], which authentication method '{method}' requires; send them in 'credentials'",
        ClientMessage = "Connection '{connectionName}' cannot connect: no secret has been set for [{missing}], which authentication method '{method}' requires; send them in 'credentials'")]
    public static partial IGenericMessage CredentialNotSet(ILogger logger, string connectionName, string method, string missing);
}
