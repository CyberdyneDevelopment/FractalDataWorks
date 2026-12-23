namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>One implementation a tenant may be created as (FDW-9989).</summary>
public class TenantImplementationEntry
{
    /// <summary>Gets or sets the implementation's name, which a create request states.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets what a tenant of the implementation is, in one sentence.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets whether a user may switch into a tenant of the implementation.</summary>
    public bool IsSelectable { get; set; }

    /// <summary>Gets or sets whether a tenant of the implementation can never be deleted.</summary>
    public bool IsPermanent { get; set; }
}
