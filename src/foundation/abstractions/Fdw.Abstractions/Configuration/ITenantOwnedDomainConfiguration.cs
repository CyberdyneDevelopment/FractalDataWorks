using System;

namespace Fdw.Configuration;

/// <summary>
/// A domain record that holds the tenant its member belongs to, so a member's name is its own within that tenant and not across tenants (FDW-9990).
/// </summary>
/// <remarks>
/// A write finds the member it changes by its name. A caller can see the rows of several tenants, and two tenants may each have a member with the same name, so a
/// write to a domain whose record implements this looks among the members of the record's own tenant only.
/// <para>
/// TenantId is a list field, so it is in three places: this record, the implementation class (a read stamps the record's fields on it by name, and fails when one is
/// missing) and the fields the domain's container declares.
/// </para>
/// <para>
/// A read by text is not narrowed: a text that finds members of two tenants is refused as ambiguous, and the caller reads by id. The text itself may be
/// the member's id (FDW-10677).
/// </para>
/// </remarks>
public interface ITenantOwnedDomainConfiguration : IDomainConfiguration
{
    /// <summary>Gets or sets the durable id of the tenant the member belongs to.</summary>
    Guid TenantId { get; set; }
}
