using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.SecretManagers.Abstractions.Results;

/// <summary>
/// A request from a caller who is not a platform administrator stated which secret manager or key a service reads (FDW-9223).
/// </summary>
/// <remarks>HTTP 400. The secret a service reads is a platform administrator's to state.</remarks>
[TypeOption(typeof(SecretManagerResultCodes), "SecretReferenceReserved", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SecretReferenceReservedCode : SecretManagerResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="SecretReferenceReservedCode"/> class.</summary>
    public SecretReferenceReservedCode()
        : base(20002, "SecretReferenceReserved",
            ResultSeverities.ByName("Error"),
            "'{owner}' sets '{property}', which names the secret it reads; only a platform administrator states that",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
