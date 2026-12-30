using System;
using Fdw.Configuration;

namespace Fdw.Services.Configuration;

/// <summary>Declares that an organization can own a provider's members, whose domain record is an <see cref="IOrganizationOwnedDomainConfiguration"/> (FDW-10410).</summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
public interface IOrganizationOwnedConfigurationProvider<in TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gives a member that states no owner to an organization.</summary>
    /// <param name="record">The member.</param>
    /// <param name="organizationId">The organization.</param>
    /// <returns>True when the member belongs to the organization; false when it states another owner, which is kept, or cannot belong to one.</returns>
    bool GiveTo(TImplementationConfiguration record, Guid organizationId);
}
