using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Workspaces;

/// <summary>States that <see cref="WorkspaceRoleConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "WorkspaceRoleConfiguration")]
public sealed class WorkspaceRoleConfigurationNoValidation : UnvalidatedConfiguration<WorkspaceRoleConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceRoleConfigurationNoValidation"/> class.</summary>
    public WorkspaceRoleConfigurationNoValidation()
        : base("WorkspaceRoleConfiguration", "The row is checked with the rest of its owner by WorkspaceContentRules, which sees the roles, the rights and the item types together.")
    {
    }
}
