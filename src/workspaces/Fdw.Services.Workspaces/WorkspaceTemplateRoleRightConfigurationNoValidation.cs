using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Workspaces;

/// <summary>States that <see cref="WorkspaceTemplateRoleRightConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "WorkspaceTemplateRoleRightConfiguration")]
public sealed class WorkspaceTemplateRoleRightConfigurationNoValidation : UnvalidatedConfiguration<WorkspaceTemplateRoleRightConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateRoleRightConfigurationNoValidation"/> class.</summary>
    public WorkspaceTemplateRoleRightConfigurationNoValidation()
        : base("WorkspaceTemplateRoleRightConfiguration", "The row is checked with the rest of its owner by WorkspaceContentRules, which sees the roles, the rights and the item types together.")
    {
    }
}
