using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the workspace template configuration.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "WorkspaceTemplateConfiguration")]
public sealed class WorkspaceTemplateConfigurationCommand : ConfigurationCommandBase<WorkspaceTemplateConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateConfigurationCommand"/> class.</summary>
    public WorkspaceTemplateConfigurationCommand() : base("WorkspaceTemplateConfiguration") { }
}
