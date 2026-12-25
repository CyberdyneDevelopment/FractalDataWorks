using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Workspaces;

/// <summary>States that <see cref="WorkspaceRoleRightConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "WorkspaceRoleRightConfiguration")]
public sealed class WorkspaceRoleRightConfigurationNoValidation : UnvalidatedConfiguration<WorkspaceRoleRightConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceRoleRightConfigurationNoValidation"/> class.</summary>
    public WorkspaceRoleRightConfigurationNoValidation()
        : base("WorkspaceRoleRightConfiguration", "The row is checked with the rest of its owner by WorkspaceContentRules, which sees the roles, the rights and the item types together.")
    {
    }
}
