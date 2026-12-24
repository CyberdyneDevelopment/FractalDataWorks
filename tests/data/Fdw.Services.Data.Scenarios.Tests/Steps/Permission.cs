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
    /// A platform administrator (the seeded Admin role in the global tenant), for the secret manager list, which asks <c>system:admin</c>, a policy no permission grants
    /// (FDW-8147), and for the identities, whose secret reference only a platform administrator states (FDW-9223).
    /// </summary>
    Secrets,

    /// <summary>
    /// A tenant administrator: the seeded Admin role held in the scenarios' own tenant, not the global one, so not a platform administrator (FDW-9246). It reaches
    /// none of the secret managers the platform seeded.
    /// </summary>
    TenantAdministrator,

    /// <summary>A person who may read the list of all data stores' containers and not the data stores.</summary>
    Containers,

    /// <summary>A person who may read and change connections, evaluations, transformations and workspaces.</summary>
    Configure,

    /// <summary>A person who may read and change workspaces, data sets and data stores, to make two workspaces, promote between them and read what moved (FDW-8982).</summary>
    Promote,

    /// <summary>A person of the scenarios' own tenant who may read, make and delete categories (FDW-9615).</summary>
    Glossary,

    /// <summary>
    /// A person who acts in the global tenant and may make and delete categories and glossary terms (FDW-9615): what it writes is shared, and it reads
    /// every tenant's categories, so it can try to file a shared term under one tenant's own category.
    /// </summary>
    GlossaryGlobal,

    /// <summary>A data engineer of the scenarios' own tenant, who may schedule maintenance pipelines.</summary>
    Maintain,

    /// <summary>A data engineer of the global tenant, who may schedule maintenance pipelines.</summary>
    MaintainGlobal,
}
