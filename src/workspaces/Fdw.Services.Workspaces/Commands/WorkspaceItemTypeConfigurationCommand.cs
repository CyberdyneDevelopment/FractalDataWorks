using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the WorkspaceItemType child configuration.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "WorkspaceItemType")]
public sealed class WorkspaceItemTypeConfigurationCommand : ConfigurationCommandBase<WorkspaceItemTypeConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemTypeConfigurationCommand"/> class.</summary>
    public WorkspaceItemTypeConfigurationCommand() : base("WorkspaceItemType") { }
}
