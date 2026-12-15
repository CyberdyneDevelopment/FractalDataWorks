using System.ComponentModel.DataAnnotations.Schema;
using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;

namespace Fdw.Services.Identity.ClientCredentials;

/// <summary>
/// Typed configuration body for the client-credentials mechanism — a service proving its identity
/// with an OAuth 2.0 client-credentials grant against any conforming token endpoint. FDW's own
/// OpenIddict authorization server is the usual target.
/// </summary>
/// <remarks>
/// <para>
/// This is the mechanism for service-to-service calls that stay inside the deployment: the scheduler
/// dispatching a pipeline to the ETL server, the ETL server calling back into the API. No external
/// identity provider is involved, so it is the mechanism that can be stood up and proven with nothing
/// but FDW itself.
/// </para>
/// <para>
/// The client secret is <b>not</b> stored here. <see cref="SecretManagerName"/> and
/// <see cref="SecretKeyName"/> name where to resolve it through <c>ISecretManager</c>, the same way
/// every other FDW component reads a secret. A secret value in a configuration row would be a secret
/// at rest in the configuration database, which is the thing this domain exists to reduce.
/// </para>
/// <para>
/// Why this exists as a mechanism rather than as a second outbound abstraction: acquiring a token for
/// this process is one question, and the provider answering it is configuration. FDW previously
/// declared a separate <c>IOutboundCredentialService</c> for exactly this case; it was a second answer
/// to the same question, and callers would have had to know which of the two their peer had been
/// wired with. It never acquired an implementation and has been deleted. <c>TokenEndpoint</c> pointing
/// at one server's <c>/connect/token</c> rather than another's is the entire difference between this
/// mechanism and any other, and that belongs in a configuration row — which is also why this mechanism
/// is named for the technology, not for whose instance it happens to point at.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Identity", ServiceType = "ClientCredentials")]
public partial class ClientCredentialsConfiguration : IIdentityServiceImplementationConfiguration, IDescribedConfiguration, IIdentityTokenAddress, ISecretReference
{
    /// <summary>Gets or sets the domain this implementation belongs to.</summary>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Implementation { get; set; } = string.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClientCredentialsConfiguration"/> class.
    /// </summary>
    public ClientCredentialsConfiguration()
    {
    }

    /// <summary>Gets or sets the durable logical identity across versions. No default — the database assigns identity.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name this configuration is resolved by.</summary>
    // Why it maps with no column of its own: the name is the domain's, and there is one
    // name for a configured member. The domain provider joins the domain row to this one,
    // and the join's result set is what carries it in.
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the issuer URL of the authorization server (e.g. <c>https://api.example.dev/</c>).</summary>
    public string? Issuer { get; set; }

    /// <summary>Gets or sets the absolute token endpoint URL — the server's <c>/connect/token</c>.</summary>
    public string? TokenEndpoint { get; set; }

    /// <summary>Gets or sets the client id registered for this service at that server (e.g. <c>fdw.scheduler</c>).</summary>
    public string? ClientId { get; set; }

    /// <summary>Gets or sets the name of the secret manager that holds this identity's client secret.</summary>
    public string? SecretManagerName { get; set; }

    /// <summary>Gets or sets the key within the secret manager under which the client secret is stored.</summary>
    public string? SecretKeyName { get; set; }

    /// <inheritdoc/>
    /// <remarks>Only a platform administrator states the secret reference; an identity whose reference no administrator stated does not read it (FDW-9223).</remarks>
    public Guid? SecretReferenceStatedBy { get; set; }

    /// <summary>Gets or sets the space-delimited scopes requested when no caller supplies them.</summary>
    public string? Scopes { get; set; }

    /// <summary>Gets or sets an optional human-readable description for this configuration; <see langword="null"/> on a record that was read.</summary>
    // Why [NotStored]: the description is kept in the descriptions table under the type Identity (FDW-6208), so the column is gone and no read selects it and no save writes it. This domain never fills
    // a record on load, so the member is null on a record that was read and null on a save that states none, which keeps the stored text; a text is written and a stated blank removes it.
    [NotStored]
    public string? Description { get; set; }

    // ── Tenant / visibility / audit ──────────────────────────────────────────

    /// <summary>Gets or sets the tenant identifier for tenant isolation. Null means system-wide.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Gets or sets the optional visibility group identifier.</summary>
    public Guid? VisibilityGroupId { get; set; }

    /// <summary>Gets or sets the source create date (set by DB).</summary>
    public DateTimeOffset CreateDate { get; set; }

    /// <summary>Gets or sets the user who created this record.</summary>
    public string? CreateBy { get; set; }

    /// <summary>Gets or sets the on-behalf-of user for create (impersonation).</summary>
    public string? CreateOnBehalfOf { get; set; }

    /// <summary>Gets or sets the last modification date.</summary>
    public DateTimeOffset? ModifyDate { get; set; }

    /// <summary>Gets or sets the user who last modified this record.</summary>
    public string? ModifyBy { get; set; }

    /// <summary>Gets or sets the on-behalf-of user for modify (impersonation).</summary>
    public string? ModifyOnBehalfOf { get; set; }
}
