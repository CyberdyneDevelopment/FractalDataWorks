using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// The moment the server-side session of a principal began (FDW-8503), written to the full precision it was stored with. Only a principal
/// a session authenticated carries it; no token does. What is minted or started from the session is compared with the endings of the user's
/// sign-ins from this moment.
/// </summary>
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
[TypeOption(typeof(ClaimDefinitions), "sessionStarted")]
public sealed class SessionStartedClaim : ClaimDefinitionBase
{
    /// <summary>Initializes a new instance of the <see cref="SessionStartedClaim"/> class.</summary>
    public SessionStartedClaim() : base(name: "sessionStarted", isArray: false, isSessionBound: true, TokenDestinations.AccessToken) { }
}
