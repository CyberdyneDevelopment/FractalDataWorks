using System;
using System.Collections.Generic;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Response for the current authenticated user's information.
/// </summary>
public class GetMeResponse
{
    /// <summary>
    /// Gets or sets the user ID.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the username.
    /// </summary>
    public required string Username { get; set; }

    /// <summary>
    /// Gets or sets the email address.
    /// </summary>
    public string? Email { get; set; }

    /// <summary>
    /// Gets or sets the user's roles.
    /// </summary>
    public IList<string> Roles { get; set; } = [];

    /// <summary>
    /// Gets or sets the user's permissions.
    /// </summary>
    public IList<string> Permissions { get; set; } = [];

    /// <summary>
    /// Gets or sets the current tenant ID, if any.
    /// </summary>
    public Guid? TenantId { get; set; }

    /// <summary>
    /// Gets or sets the tenant the caller's credential says it serves (FDW-8366), or null when it carries no audience.
    /// </summary>
    /// <remarks>
    /// Read from the credential's <c>audience</c> claim and never from the stored user, so it says what this key or session carries: an API
    /// key is opaque, and nothing else tells its holder.
    /// </remarks>
    public Guid? AudienceTenantId { get; set; }

    /// <summary>
    /// Gets or sets the tenant IDs the user has access to.
    /// </summary>
    public IList<Guid> AvailableTenants { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the caller administers the whole platform: the Admin role held in the
    /// global tenant, decided server-side by <c>ISystemRoleConfiguration.IsPlatformAdmin</c>.
    /// </summary>
    /// <remarks>
    /// Stated here because a browser signed in by a server-side session (FDW-903) holds no token to
    /// read a <c>globalTenant</c> claim from. It is for display only; every action it unlocks is
    /// authorised again on the server.
    /// </remarks>
    public bool IsPlatformAdmin { get; set; }
}
