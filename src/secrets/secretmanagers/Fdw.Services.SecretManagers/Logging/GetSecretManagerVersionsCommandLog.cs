using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.SecretManagers.Logging;

/// <summary>
/// Message logging for <see cref="Fdw.Services.SecretManagers.Commands.GetSecretManagerVersionsCommand"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SECRETMGR")]
public static partial class GetSecretManagerVersionsCommandLog<T>
{
    [MessageLogging(
        EventId = 12005,
        Level = LogLevel.Trace,
        Message = "GetSecretManagerVersionsCommand constructed for container '{container}' secret '{secretKey}'")]
    public static partial IGenericMessage Constructed(
        ILogger<T> logger,
        string? container,
        string secretKey);
}
