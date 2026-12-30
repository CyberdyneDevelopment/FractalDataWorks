using Fdw.Collections.Attributes;

namespace Fdw.Claims.Abstractions;

/// <summary>
/// The RFC 9396 <c>authorization_details</c> claim (section 9.1): a JSON array of the details the token grants, each with its <c>type</c>.
/// </summary>
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
[TypeOption(typeof(ClaimDefinitions), "authorization_details")]
public sealed class AuthorizationDetailsClaim : ClaimDefinitionBase
{
    /// <summary>Initializes a new instance of the <see cref="AuthorizationDetailsClaim"/> class.</summary>
    public AuthorizationDetailsClaim() : base(name: "authorization_details", isArray: true, isSessionBound: false, TokenDestinations.AccessToken) { }
}
