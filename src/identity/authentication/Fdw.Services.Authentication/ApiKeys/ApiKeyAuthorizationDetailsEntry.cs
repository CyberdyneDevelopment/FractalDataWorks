using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Authentication.ApiKeys;

/// <summary>
/// One row of <c>auth.ApiKeyAuthorizationDetails</c> (AuthDb, FDW-9649): the RFC 9396 authorization details an API key was created with, as the JSON
/// array <see cref="Authorization.AuthorizationDetailsJson"/> writes. A key given none has no row.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class ApiKeyAuthorizationDetailsEntry
{
    /// <summary>Gets or sets the key's id: an agent key's <c>KeyId</c> or a personal access token's id.</summary>
    public Guid KeyId { get; set; }

    /// <summary>Gets or sets the key's details, the RFC 9396 JSON array.</summary>
    public string AuthorizationDetails { get; set; } = string.Empty;
}
