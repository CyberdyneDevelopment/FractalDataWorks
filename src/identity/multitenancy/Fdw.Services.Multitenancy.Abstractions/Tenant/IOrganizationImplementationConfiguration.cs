using System;
using Fdw.Configuration;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>The contract every organization implementation carries: the organization's own fields, which its domain row holds (FDW-9990).</summary>
/// <remarks>
/// An organization has no fields but the ones its list shows, and they are stored on the domain row. A read stamps
/// them on the record and a save takes them from it. The implementation row holds the key to the domain row and the tenant, as every tenant's row does.
/// </remarks>
public interface IOrganizationImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets the durable id of the tenant the organization belongs to.</summary>
    Guid TenantId { get; set; }

    /// <summary>Gets or sets the organization's slug, unique within its tenant.</summary>
    string Slug { get; set; }

    /// <summary>Gets or sets whether this is the tenant's default organization: the one a request uses when it states none.</summary>
    bool IsDefault { get; set; }

    /// <summary>Gets or sets whether this is the tenant's admin organization.</summary>
    bool IsAdminOrg { get; set; }

    /// <summary>Gets or sets whether the organization is active.</summary>
    bool IsActive { get; set; }

    /// <summary>Gets or sets the durable id of the organization's own default workspace; <see langword="null"/> when it has none.</summary>
    Guid? DefaultWorkspaceId { get; set; }
}
