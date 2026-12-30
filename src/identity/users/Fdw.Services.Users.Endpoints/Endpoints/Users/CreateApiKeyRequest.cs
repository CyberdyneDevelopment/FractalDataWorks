using System;
using System.Text.Json;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Request to mint an API key for an account.
/// </summary>
public class CreateApiKeyRequest : UserScopedRequest
{
    /// <summary>Gets or sets the label shown in key listings.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the kind: <c>user</c> or <c>agent</c>. Required — the two authenticate as
    /// different principals, so neither is assumed.
    /// </summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets when the key stops working. Null is a key that does not expire.</summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>
    /// Gets or sets the RFC 9396 authorization details the key is created with (FDW-9649): a JSON array of details, each of a declared type and
    /// each within the details the caller's own credential carries. Absent, null or <c>[]</c>, the key carries none, as every key made before.
    /// </summary>
    public JsonElement? AuthorizationDetails { get; set; }
}
