using System;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>A request about the apps of one tenant (FDW-9996).</summary>
public class TenantAppsRequest
{
    /// <summary>Gets or sets the tenant, from the route.</summary>
    public Guid TenantId { get; set; }
}
