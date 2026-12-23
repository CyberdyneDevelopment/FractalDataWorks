using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Multitenancy.Configuration;

/// <summary>A tenant as its list shows it: the four properties every domain has, its slug and whether it is active (FDW-9986).</summary>
/// <remarks>
/// Read from <c>tenant.Tenants</c> alone, in one query per page. What the tenant is (the home tenant, a tenant users work in, a tenant of the platform) is its
/// <c>Implementation</c>, answered by <see cref="TenantImplementations"/>. The tenant is found by its name or its slug.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public partial class TenantDomainConfiguration : DomainConfiguration, ISluggedDomainConfiguration
{
    /// <inheritdoc/>
    public string Slug { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the tenant is active: nobody may act in a tenant that is not.</summary>
    public bool IsActive { get; set; }
}
