using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.SecretManagers.Logging;

/// <summary>
/// Message logging for <see cref="Fdw.Services.SecretManagers.Commands.VerifyCredentialCommand"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SECRETMGR")]
public static partial class VerifyCredentialCommandLog<T>
{
    [MessageLogging(
        EventId = 12008,
        Level = LogLevel.Trace,
        Message = "VerifyCredentialCommand constructed for user '{userId}' credential type '{credentialType}'")]
    public static partial IGenericMessage Constructed(
        ILogger<T> logger,
        System.Guid userId,
        string credentialType);

    [MessageLogging(
        EventId = 20000,
        Level = LogLevel.Critical,
        Message = "VerifyCredentialCommand: required value '{parameterName}' is missing")]
    public static partial IGenericMessage RequiredValueMissing(
        ILogger<T> logger,
        string parameterName);
}
