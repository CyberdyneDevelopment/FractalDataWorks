namespace Fdw.Services.Identity.Abstractions;

/// <summary>
/// An identity configuration that asks an address of its own for a token (FDW-9223, FDW-9226).
/// </summary>
/// <remarks>
/// The address is stated by whoever creates the identity, and the host posts the identity's credentials to it, so it is one of the addresses
/// the platform administrator allows the host to call (<c>AllowedOutboundAddresses</c>): a create route asks that of this member, and the identity
/// HTTP client asks it again of every request it sends.
/// </remarks>
public interface IIdentityTokenAddress
{
    /// <summary>Gets the absolute token endpoint address the identity posts to; null or empty when none is stated.</summary>
    string? TokenEndpoint { get; }
}
