using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.SecretManagers.Abstractions.Results;

/// <summary>
/// A platform administrator stated which secret a service reads, but the request carries no user id to record it under (FDW-9223).
/// </summary>
/// <remarks>HTTP 400. The reference is recorded with the administrator who stated it; without an id it would be stored unattested and refused at use.</remarks>
[TypeOption(typeof(SecretManagerResultCodes), "SecretReferenceCallerUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SecretReferenceCallerUnknownCode : SecretManagerResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="SecretReferenceCallerUnknownCode"/> class.</summary>
    public SecretReferenceCallerUnknownCode()
        : base(20003, "SecretReferenceCallerUnknown",
            ResultSeverities.ByName("Error"),
            "'{owner}' names the secret it reads, and the request has no user id to record who stated it",
            isRetryable: false)
    {
    }
}
