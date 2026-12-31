using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>MessageLogging for the purposes a host's declared connections serve (FDW-10425).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class ConnectionPurposeDeclarationLog<T>
{
    /// <summary>The host lists a connection its file does not declare.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="hostName">The host that is starting.</param>
    /// <param name="connectionName">The listed connection.</param>
    [MessageLogging(EventId = 61151, Level = LogLevel.Error,
        Message = "Host '{hostName}' lists connection '{connectionName}' under ConnectionPurposes.DocumentRecords, but configurationSchema.json declares no connection by that name")]
    public static partial IGenericMessage UndeclaredConnection(ILogger<T> logger, string hostName, string? connectionName);

    /// <summary>The host lists its sign-in connection for document records.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="hostName">The host that is starting.</param>
    /// <param name="connectionName">The listed connection.</param>
    [MessageLogging(EventId = 61152, Level = LogLevel.Error,
        Message = "Host '{hostName}' lists connection '{connectionName}' under ConnectionPurposes.DocumentRecords, but it plays ConnectionRoles.Auth and holds sign-in data; declare another connection for document records")]
    public static partial IGenericMessage AuthConnection(ILogger<T> logger, string hostName, string connectionName);

    /// <summary>A declared connection was asked for document records and the host does not list it for them.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="connectionName">The declared connection.</param>
    [MessageLogging(EventId = 101031, Level = LogLevel.Warning,
        Message = "Connection '{connectionName}' was refused for document records: the host declares it and does not list it under ConnectionPurposes.DocumentRecords in configurationSchema.json",
        ClientMessage = "The connection '{connectionName}' does not serve document records on this host")]
    public static partial IGenericMessage NotForDocumentRecords(ILogger<T> logger, string connectionName);

    /// <summary>A declared connection is of a kind that keeps no document records.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="connectionName">The declared connection.</param>
    /// <param name="connectionType">The connection's class.</param>
    [MessageLogging(EventId = 61153, Level = LogLevel.Error,
        Message = "Declared connection '{connectionName}' is a {connectionType}, which keeps no document records and has no registered extension that does")]
    public static partial IGenericMessage KeepsNoDocumentRecords(ILogger<T> logger, string connectionName, string connectionType);
}
