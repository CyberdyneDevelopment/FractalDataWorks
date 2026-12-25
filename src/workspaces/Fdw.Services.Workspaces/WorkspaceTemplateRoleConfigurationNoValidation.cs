using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Workspaces;

/// <summary>States that <see cref="WorkspaceTemplateRoleConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "WorkspaceTemplateRoleConfiguration")]
public sealed class WorkspaceTemplateRoleConfigurationNoValidation : UnvalidatedConfiguration<WorkspaceTemplateRoleConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateRoleConfigurationNoValidation"/> class.</summary>
    public WorkspaceTemplateRoleConfigurationNoValidation()
        : base("WorkspaceTemplateRoleConfiguration", "The row is checked with the rest of its owner by WorkspaceContentRules, which sees the roles, the rights and the item types together.")
    {
    }
}
