using System;

namespace Fdw.Services.Users.Endpoints;

/// <summary>The tenant a user serves, its audience, as it was read (FDW-8531).</summary>
public class UserAudienceAnswer
{
    /// <summary>Gets or sets the tenant the user serves; null when the user serves none.</summary>
    public Guid? TenantId { get; set; }
}
