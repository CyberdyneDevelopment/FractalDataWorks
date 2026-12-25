using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the WorkspaceTemplateRoleRight child configuration.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "WorkspaceTemplateRoleRight")]
public sealed class WorkspaceTemplateRoleRightConfigurationCommand : ConfigurationCommandBase<WorkspaceTemplateRoleRightConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateRoleRightConfigurationCommand"/> class.</summary>
    public WorkspaceTemplateRoleRightConfigurationCommand() : base("WorkspaceTemplateRoleRight") { }
}
