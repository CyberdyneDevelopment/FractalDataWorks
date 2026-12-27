using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Connections.Results;

/// <summary>
/// A connection was asked for while a secret its authentication method requires has not been set.
/// </summary>
/// <remarks>
/// Nothing is sent to the target. The number puts the code in the Refused category (12), so it does not count toward the
/// failure thresholds of what used the connection. HTTP 409.
/// </remarks>
[TypeOption(typeof(ConnectionsResultCodes), "CredentialNotSet", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CredentialNotSetCode : ConnectionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="CredentialNotSetCode"/> class.</summary>
    public CredentialNotSetCode()
        : base(120001, "CredentialNotSet",
            ResultSeverities.ByName("Error"),
            "Connection '{name}' cannot connect: no secret has been set for [{missing}], which authentication method '{method}' requires; send them in 'credentials'",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
