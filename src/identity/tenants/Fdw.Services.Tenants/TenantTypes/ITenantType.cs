using Fdw.ServiceTypes;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Tenants;

/// <summary>A type of tenant: what a tenant of it is, and the table its rows are in. A tenant's domain row names its type.</summary>
public interface ITenantType : IServiceType
{
    /// <summary>Returns what a tenant of this type is.</summary>
    string Description { get; }

    /// <summary>Returns a value indicating whether a tenant of this type is the home tenant, whose members may act as any tenant.</summary>
    bool IsGlobal { get; }

    /// <summary>Returns a value indicating whether a user may switch into a tenant of this type.</summary>
    bool IsSelectable { get; }

    /// <summary>Returns a value indicating whether a tenant of this type can never be deleted.</summary>
    bool IsPermanent { get; }

    /// <summary>Makes a new, empty record of this type.</summary>
    /// <returns>A record whose members the caller sets before it saves it.</returns>
    ITenantImplementationConfiguration NewRecord();
}
