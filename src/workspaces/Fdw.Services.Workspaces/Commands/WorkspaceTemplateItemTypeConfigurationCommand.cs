using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the WorkspaceTemplateItemType child configuration.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "WorkspaceTemplateItemType")]
public sealed class WorkspaceTemplateItemTypeConfigurationCommand : ConfigurationCommandBase<WorkspaceTemplateItemTypeConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateItemTypeConfigurationCommand"/> class.</summary>
    public WorkspaceTemplateItemTypeConfigurationCommand() : base("WorkspaceTemplateItemType") { }
}
