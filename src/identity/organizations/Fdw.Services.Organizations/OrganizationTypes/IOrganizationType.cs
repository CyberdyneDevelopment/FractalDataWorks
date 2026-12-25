using Fdw.ServiceTypes;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Organizations;

/// <summary>A type of organization: the record an organization of it is saved as, and the table its rows are in. An organization's domain row names its type.</summary>
public interface IOrganizationType : IServiceType
{
    /// <summary>Makes a new, empty record of this type.</summary>
    /// <returns>A record whose members the caller sets before it saves it.</returns>
    IOrganizationImplementationConfiguration NewRecord();
}
