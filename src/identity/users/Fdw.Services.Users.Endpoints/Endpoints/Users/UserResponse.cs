using Fdw.Services.Users.Clients.Models;
using System;
using Fdw.Web.Endpoints.Contracts;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Response model for user information (excludes sensitive data).
/// </summary>
public class UserResponse : ResourceDetail
{
    /// <summary>
    /// Gets or sets the username.
    /// </summary>
    public required string Username { get; set; }

    /// <summary>
    /// Gets or sets the email address.
    /// </summary>
    public string? Email { get; set; }

    /// <summary>
    /// Gets or sets whether the user is active.
    /// </summary>
    public bool IsActive { get; set; }

    /// <summary>
    /// Gets or sets when the user was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets a friendly display name for the user. Defaults to Username when not set.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets when the user last logged in.
    /// </summary>
    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>
    /// Gets or sets the principal that created the user record (audit trail).
    /// </summary>
    public string? CreatedBy { get; set; }

    /// <summary>
    /// Gets or sets the tenant the user serves, as the single read of a user answers it (FDW-8531). Null means the answer did not read it,
    /// as in a list; a user read and serving no tenant has a statement whose tenant is null.
    /// </summary>
    public UserAudienceAnswer? Audience { get; set; }

    /// <summary>
    /// Gets or sets the API key minted with the account, when the request asked for one.
    /// The raw key is present only in this response.
    /// </summary>
    public ApiKeyIssued? ApiKey { get; set; }
}
