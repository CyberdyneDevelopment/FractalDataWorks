using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.SecretManagers.Logging;

/// <summary>
/// Message logging for <see cref="Fdw.Services.SecretManagers.Commands.ListSecretsManagerCommand"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SECRETMGR")]
public static partial class ListSecretsManagerCommandLog<T>
{
    [MessageLogging(
        EventId = 12003,
        Level = LogLevel.Trace,
        Message = "ListSecretsManagerCommand constructed for container '{container}'")]
    public static partial IGenericMessage Constructed(
        ILogger<T> logger,
        string? container);
}
