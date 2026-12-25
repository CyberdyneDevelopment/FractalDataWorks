using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Workspaces;

/// <summary>States that <see cref="WorkspaceItemTypeConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "WorkspaceItemTypeConfiguration")]
public sealed class WorkspaceItemTypeConfigurationNoValidation : UnvalidatedConfiguration<WorkspaceItemTypeConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemTypeConfigurationNoValidation"/> class.</summary>
    public WorkspaceItemTypeConfigurationNoValidation()
        : base("WorkspaceItemTypeConfiguration", "The row is checked with the rest of its owner by WorkspaceContentRules, which sees the roles, the rights and the item types together.")
    {
    }
}
