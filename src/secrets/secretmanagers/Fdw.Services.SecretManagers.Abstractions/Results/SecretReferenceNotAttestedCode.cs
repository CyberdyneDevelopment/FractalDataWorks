using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.SecretManagers.Abstractions.Results;

/// <summary>
/// A stored service names a secret that no platform administrator stated, so the secret is not read (FDW-9223).
/// </summary>
/// <remarks>HTTP 403. A platform administrator states the service again to attest the reference.</remarks>
[TypeOption(typeof(SecretManagerResultCodes), "SecretReferenceNotAttested", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SecretReferenceNotAttestedCode : SecretManagerResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="SecretReferenceNotAttestedCode"/> class.</summary>
    public SecretReferenceNotAttestedCode()
        : base(100000, "SecretReferenceNotAttested",
            ResultSeverities.ByName("Error"),
            "'{owner}' names a secret that no platform administrator stated; a platform administrator states the service again before the secret is read",
            isRetryable: false)
    {
    }
}
