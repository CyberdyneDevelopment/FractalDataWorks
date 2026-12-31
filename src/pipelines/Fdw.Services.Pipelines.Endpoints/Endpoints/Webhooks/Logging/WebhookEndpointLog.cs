using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints.Logging;

/// <summary>
/// MessageLogging for the webhook trigger endpoints (FDW-1884): reading a stored trigger, and the calls to a trigger's address.
/// EventId range: 20995, 90994; log lines 11006–11007 (band 1); refusals of a caller: 101998-101999.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WEBHOOK")]
public static partial class WebhookEndpointLog<T>
{
    /// <summary>Logs a webhook trigger that was saved and cannot be read back.</summary>
    [MessageLogging(EventId = 90994, Level = LogLevel.Error, Message = "Webhook trigger '{webhook}' was saved and cannot be read back")]
    public static partial IGenericMessage SavedButUnreadable(ILogger<T> logger, string webhook);

    /// <summary>Logs a stored webhook trigger of an implementation this endpoint does not read.</summary>
    [MessageLogging(EventId = 20995, Level = LogLevel.Error, Message = "Webhook trigger '{webhook}' is a {implementation} trigger, not a Webhook trigger")]
    public static partial IGenericMessage NotAWebhookTrigger(ILogger<T> logger, string webhook, string implementation);

    /// <summary>Logs a webhook trigger being made, without its secret.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information, Message = "Made webhook trigger '{webhook}' for pipeline '{pipeline}' (secret {prefix}...)")]
    public static partial IGenericMessage Made(ILogger<T> logger, string webhook, string pipeline, string prefix);

    /// <summary>Logs a new secret being made for a webhook trigger, without the secret.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information, Message = "Made a new secret for webhook trigger '{webhook}' (now {prefix}...); the old one no longer works")]
    public static partial IGenericMessage NewSecretMade(ILogger<T> logger, string webhook, string prefix);

    /// <summary>Logs a new secret asked for by a caller who may not name the trigger's run roles (FDW-11056).</summary>
    [MessageLogging(EventId = 101998, Level = LogLevel.Warning,
        Message = "No new secret for webhook trigger '{webhook}': its runs use stored run roles the caller may not name: {reason}",
        ClientMessage = "No new secret was made: this webhook's runs use run roles you do not hold ({reason}). Replace the trigger with run roles you hold, or ask somebody who holds these roles to make the secret")]
    public static partial IGenericMessage NewSecretRunRolesNotHeld(ILogger<T> logger, string webhook, string reason);

    /// <summary>Logs a new secret asked for without saying who asks (FDW-11056).</summary>
    [MessageLogging(EventId = 101999, Level = LogLevel.Error,
        Message = "No new secret for webhook trigger '{webhook}': the call states no caller, so the trigger's run roles cannot be judged. Call NewSecret with the caller",
        ClientMessage = "No new secret was made")]
    public static partial IGenericMessage NewSecretWithoutCaller(ILogger<T> logger, string webhook);
}
