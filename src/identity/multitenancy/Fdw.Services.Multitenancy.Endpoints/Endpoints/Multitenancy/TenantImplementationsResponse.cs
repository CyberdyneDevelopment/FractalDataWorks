namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>The implementations a tenant may be created as (FDW-9989).</summary>
public class TenantImplementationsResponse
{
    /// <summary>Gets or sets each implementation a tenant may be created as.</summary>
    public System.Collections.Generic.IList<TenantImplementationEntry> Implementations { get; set; } = [];
}
