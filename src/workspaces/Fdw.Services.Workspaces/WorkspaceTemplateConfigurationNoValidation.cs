using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Workspaces;

/// <summary>States that <see cref="WorkspaceTemplateConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "WorkspaceTemplateConfiguration")]
public sealed class WorkspaceTemplateConfigurationNoValidation : UnvalidatedConfiguration<WorkspaceTemplateConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateConfigurationNoValidation"/> class.</summary>
    public WorkspaceTemplateConfigurationNoValidation()
        : base("WorkspaceTemplateConfiguration", "The template is checked with its item types and roles by WorkspaceContentRules, which sees the roles, the rights and the item types together.")
    {
    }
}
