using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.SecretManagers.Logging;

/// <summary>
/// Message logging for <see cref="Fdw.Services.SecretManagers.Commands.GetCertificateManagerCommand"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SECRETMGR")]
public static partial class GetCertificateManagerCommandLog<T>
{
    [MessageLogging(
        EventId = 12004,
        Level = LogLevel.Trace,
        Message = "GetCertificateManagerCommand constructed for container '{container}' certificate '{certificateName}'")]
    public static partial IGenericMessage Constructed(
        ILogger<T> logger,
        string? container,
        string certificateName);

    [MessageLogging(
        EventId = 20000,
        Level = LogLevel.Critical,
        Message = "GetCertificateManagerCommand: required value '{parameterName}' is missing")]
    public static partial IGenericMessage RequiredValueMissing(
        ILogger<T> logger,
        string parameterName);
}
