using Fdw.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Organizations;

/// <summary>Base class of the organization types.</summary>
public abstract class OrganizationType : ServiceTypeBase<IGenericService, IOrganizationTypeFactory, IServiceConfiguration>, IOrganizationType
{
    /// <summary>Initializes a new instance of the <see cref="OrganizationType"/> class.</summary>
    /// <param name="name">The name an organization's row states.</param>
    /// <param name="displayName">The name people read.</param>
    /// <param name="description">What an organization of this type is.</param>
    /// <param name="defaultContainerName">The table its rows are in.</param>
    protected OrganizationType(string name, string displayName, string description, string defaultContainerName)
        : base(name, "OrganizationTypes", displayName, description, category: "Organization",
               defaultDataStoreName: () => PlatformConnection.Name,
               defaultPathName: "tenant",
               defaultContainerName: defaultContainerName)
    {
    }

    /// <inheritdoc/>
    public abstract IOrganizationImplementationConfiguration NewRecord();
}
