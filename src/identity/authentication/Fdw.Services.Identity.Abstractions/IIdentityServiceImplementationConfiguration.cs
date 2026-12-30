using Fdw.Configuration;

namespace Fdw.Services.Identity.Abstractions;

/// <summary>
/// Marker interface for typed identity-service body configurations (e.g. a client-credentials body
/// carrying issuer/client id/secret reference, or a JWT-assertion body carrying issuer and
/// assertion source).
/// </summary>
/// <remarks>
/// Each typed body implements this interface directly rather than inheriting a concrete header
/// class. The header (the domain row) carries a
/// <c>[NotMapped] IIdentityServiceImplementationConfiguration? Configuration</c> populated on the read path,
/// mirroring every other polymorphic header/typed-body domain (Connection, SecretManager,
/// TokenManager).
/// <para>
/// The contract needs no description. A body whose kind keeps one implements <see cref="IDescribedConfiguration"/> as well; its text is kept in the descriptions table under the
/// type Identity and never stored with the body (FDW-6208). A body that does not implement it is saved and read with no description, and the text stored for it is left as it is.
/// </para>
/// </remarks>
public interface IIdentityServiceImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>
    /// Gets the identity provider's issuer URL — the authority this configuration obtains tokens
    /// from, and the <c>iss</c> a receiving service will see on the resulting token.
    /// </summary>
    string? Issuer { get; }
}
