using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>A policy type (FDW-9493): what it acts on, when, and the fields of its configuration.</summary>
public sealed class PolicyTypeResponse
{
    /// <summary>Gets or sets the type's name, the <c>type</c> a policy states.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the name the type is shown under.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Gets or sets what the type does.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the subjects a policy of the type can act on.</summary>
    public IReadOnlyList<string> ActsOn { get; set; } = [];

    /// <summary>Gets or sets when it acts: when a rule fires, or when a run is admitted.</summary>
    public string ActsAt { get; set; } = string.Empty;

    /// <summary>Gets or sets the fields of the type's configuration.</summary>
    public IReadOnlyList<PolicyConfigurationFieldResponse> ConfigurationFields { get; set; } = [];
}
