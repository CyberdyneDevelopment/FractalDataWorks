using System;

namespace Fdw.Services.Users.Endpoints;

/// <summary>The request that sets the tenant a user serves (FDW-8366).</summary>
public class SetUserAudienceRequest : UserScopedRequest
{
    /// <summary>Gets or sets the tenant the user serves. It has no default: the route refuses a request without it.</summary>
    public Guid? TenantId { get; set; }
}
