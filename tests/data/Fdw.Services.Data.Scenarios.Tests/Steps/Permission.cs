namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What a person in a scenario holds.</summary>
internal enum Permission
{
    None,
    Read,
    Write,

    /// <summary>A person of another tenant who may read data sets.</summary>
    OtherTenant,

    /// <summary>A person who may change server settings.</summary>
    Settings,

    /// <summary>A person who may read and change the things the domain lists show.</summary>
    Lists,

    /// <summary>A person of another tenant who may read the domain lists.</summary>
    OtherTenantLists,

    /// <summary>
    /// A platform administrator (the seeded Admin role in the global tenant), for the secret manager list alone: it asks <c>system:admin</c>, a policy no
    /// permission grants (FDW-8147).
    /// </summary>
    Secrets,

    /// <summary>A person who may read the list of all data stores' containers and not the data stores.</summary>
    Containers,

    /// <summary>A person who may read and change connections, evaluations, transformations and workspaces.</summary>
    Configure,
}
