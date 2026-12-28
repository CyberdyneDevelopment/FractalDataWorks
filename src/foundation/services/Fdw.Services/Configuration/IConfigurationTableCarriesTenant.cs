using Fdw.Configuration;

namespace Fdw.Services.Configuration;

/// <summary>
/// Declared by a domain provider whose table has a <c>TenantId</c> column that its record does not carry (FDW-10906).
/// </summary>
/// <remarks>
/// A read, a change and a delete by name under a system context are then limited to the context's tenant, as for a record that is
/// <see cref="ITenantOwnedDomainConfiguration"/> or <see cref="IOrganizationOwnedDomainConfiguration"/>
/// (FDW-10867). The column's value still comes from the database when a member is made.
/// </remarks>
public interface IConfigurationTableCarriesTenant
{
}
