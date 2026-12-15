namespace Fdw.Services.Users.Abstractions;

/// <summary>
/// Who besides a platform administrator may change a user's audience, the tenant the user serves (FDW-8386).
/// </summary>
/// <remarks>
/// Configuration, never code: the default is the users service type option's declared <c>TenantAdministratorsSetOwnAudience</c>, which is off; a host
/// changes it at registration with <c>ServiceTypeDefaults.Override</c>, and a value stated under <c>Users:Default</c> wins.
/// </remarks>
public sealed class UserAudiencePolicy
{
    /// <summary>Initializes a new instance of the <see cref="UserAudiencePolicy"/> class.</summary>
    /// <param name="tenantAdministratorsSetOwnAudience">Whether a tenant's administrator may use its own tenant.</param>
    public UserAudiencePolicy(bool tenantAdministratorsSetOwnAudience)
    {
        TenantAdministratorsSetOwnAudience = tenantAdministratorsSetOwnAudience;
    }

    /// <summary>
    /// Gets a value indicating whether a tenant's administrator may set its own tenant as the audience of a user homed in it, and clear it.
    /// </summary>
    public bool TenantAdministratorsSetOwnAudience { get; }
}
