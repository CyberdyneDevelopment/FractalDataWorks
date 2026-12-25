using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the WorkspaceTemplateRole child configuration.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "WorkspaceTemplateRole")]
public sealed class WorkspaceTemplateRoleConfigurationCommand : ConfigurationCommandBase<WorkspaceTemplateRoleConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateRoleConfigurationCommand"/> class.</summary>
    public WorkspaceTemplateRoleConfigurationCommand() : base("WorkspaceTemplateRole") { }
}
