namespace Fdw.Services.Apps.Endpoints;

/// <summary>Switches an app on or off for a tenant (FDW-9996).</summary>
public sealed class SetTenantAppRequest : TenantAppsRequest
{
    /// <summary>Gets or sets the app's name or its slug, from the route.</summary>
    public string App { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the tenant has the app from now on. A request that does not state it is refused.</summary>
    public bool? Enabled { get; set; }
}
