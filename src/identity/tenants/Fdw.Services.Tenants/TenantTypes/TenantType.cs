using Fdw.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Tenants;

/// <summary>Base class of the tenant types.</summary>
/// <remarks>A member of the global tenant may act as any tenant, so only this package can make a type global: the constructor a type of another package calls does not offer it.</remarks>
public abstract class TenantType : ServiceTypeBase<IGenericService, ITenantTypeFactory, IServiceConfiguration>, ITenantType
{
    /// <summary>Initializes a new instance of the <see cref="TenantType"/> class for a tenant that is not the global one.</summary>
    /// <param name="name">The name a tenant's row states.</param>
    /// <param name="displayName">The name people read.</param>
    /// <param name="description">What a tenant of this type is.</param>
    /// <param name="defaultContainerName">The table its rows are in.</param>
    /// <param name="isSelectable">Whether a user may switch into a tenant of this type.</param>
    /// <param name="isPermanent">Whether a tenant of this type can never be deleted.</param>
    protected TenantType(string name, string displayName, string description, string defaultContainerName, bool isSelectable, bool isPermanent)
        : this(name, displayName, description, defaultContainerName, isSelectable, isPermanent, isGlobal: false)
    {
    }

    private protected TenantType(
        string name, string displayName, string description, string defaultContainerName, bool isSelectable, bool isPermanent, bool isGlobal)
        : base(name, "TenantTypes", displayName, description, category: "Tenant",
               defaultDataStoreName: () => PlatformConnection.Name,
               defaultPathName: "tenant",
               defaultContainerName: defaultContainerName)
    {
        IsSelectable = isSelectable;
        IsPermanent = isPermanent;
        IsGlobal = isGlobal;
    }

    /// <inheritdoc/>
    public bool IsGlobal { get; }

    /// <inheritdoc/>
    public bool IsSelectable { get; }

    /// <inheritdoc/>
    public bool IsPermanent { get; }

    /// <inheritdoc/>
    public abstract ITenantImplementationConfiguration NewRecord();
}
