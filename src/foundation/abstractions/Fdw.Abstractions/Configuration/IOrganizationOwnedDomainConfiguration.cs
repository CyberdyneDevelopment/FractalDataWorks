using System;

namespace Fdw.Configuration;

/// <summary>A domain record that holds the organization its member belongs to, so a list can be narrowed to one organization in one read of the domain table (FDW-9999).</summary>
/// <remarks>
/// A member belongs to one organization or to none. None means that it belongs to the tenant as a whole. The organization does not decide who may read the member: row security
/// and the caller's permissions do, as they do for a member with no organization.
/// <para>
/// OrganizationId is a list field, so it is in three places: this record, the implementation class (a read stamps the record's fields on it by name, and a save takes them from it)
/// and the fields the domain's container declares.
/// </para>
/// </remarks>
public interface IOrganizationOwnedDomainConfiguration : IDomainConfiguration
{
    /// <summary>Gets or sets the durable id of the organization the member belongs to; null when it belongs to the tenant as a whole.</summary>
    Guid? OrganizationId { get; set; }
}
