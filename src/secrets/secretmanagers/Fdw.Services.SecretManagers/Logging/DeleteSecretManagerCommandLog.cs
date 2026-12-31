using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.SecretManagers.Logging;

/// <summary>
/// Message logging for <see cref="Fdw.Services.SecretManagers.Commands.DeleteSecretManagerCommand"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SECRETMGR")]
public static partial class DeleteSecretManagerCommandLog<T>
{
    [MessageLogging(
        EventId = 12001,
        Level = LogLevel.Trace,
        Message = "DeleteSecretManagerCommand constructed for container '{container}' secret '{secretKey}'")]
    public static partial IGenericMessage Constructed(
        ILogger<T> logger,
        string? container,
        string secretKey);

    [MessageLogging(
        EventId = 20000,
        Level = LogLevel.Critical,
        Message = "DeleteSecretManagerCommand: required value '{parameterName}' is missing")]
    public static partial IGenericMessage RequiredValueMissing(
        ILogger<T> logger,
        string parameterName);
}
