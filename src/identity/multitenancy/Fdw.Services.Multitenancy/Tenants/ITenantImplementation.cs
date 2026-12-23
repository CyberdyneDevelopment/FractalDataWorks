using Fdw.Services.Multitenancy.Configuration;
namespace Fdw.Services.Multitenancy;

/// <summary>What a tenant implementation means for the people who use the tenant (FDW-9986).</summary>
public interface ITenantImplementation
{
    /// <summary>Gets the option's id.</summary>
    int Id { get; }

    /// <summary>Gets the name a tenant's <c>Implementation</c> holds.</summary>
    string Name { get; }

    /// <summary>Gets what a tenant of this implementation is, in one sentence.</summary>
    string Description { get; }

    /// <summary>Gets a value indicating whether this is the home tenant, whose members may act as any tenant.</summary>
    bool IsGlobal { get; }

    /// <summary>Gets a value indicating whether a user may switch into the tenant.</summary>
    bool IsSelectable { get; }

    /// <summary>Gets a value indicating whether a tenant of this implementation can never be deleted (FDW-9989).</summary>
    bool IsPermanent { get; }

    /// <summary>Makes an empty record of this implementation, for a new tenant to be written on.</summary>
    /// <returns>The record.</returns>
    ITenantImplementationConfiguration NewRecord();
}
