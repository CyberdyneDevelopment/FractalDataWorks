using Fdw.Results;
using Fdw.Services.Etl.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Webhooks;

/// <summary>Builds the answer to a webhook trigger request that is refused.</summary>
public static class WebhookRefusal
{
    /// <summary>A refusal that carries the reason.</summary>
    /// <typeparam name="TValue">The type the request answers.</typeparam>
    /// <param name="reason">Why the trigger is refused.</param>
    /// <param name="logger">The logger the refusal writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult<TValue> Of<TValue>(string reason, ILogger logger) =>
        GenericResult<TValue>.Failure(EtlResultCodes.ByName("InvalidWebhook"), logger, ResultDetails.Create("Reason", reason));
}
