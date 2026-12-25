using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Workspaces;

/// <summary>States that <see cref="WorkspaceTemplateItemTypeConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "WorkspaceTemplateItemTypeConfiguration")]
public sealed class WorkspaceTemplateItemTypeConfigurationNoValidation : UnvalidatedConfiguration<WorkspaceTemplateItemTypeConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateItemTypeConfigurationNoValidation"/> class.</summary>
    public WorkspaceTemplateItemTypeConfigurationNoValidation()
        : base("WorkspaceTemplateItemTypeConfiguration", "The row is checked with the rest of its owner by WorkspaceContentRules, which sees the roles, the rights and the item types together.")
    {
    }
}
