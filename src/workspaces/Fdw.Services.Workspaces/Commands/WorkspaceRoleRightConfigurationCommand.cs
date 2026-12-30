using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the WorkspaceRoleRight child configuration.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "WorkspaceRoleRight")]
public sealed class WorkspaceRoleRightConfigurationCommand : ConfigurationCommandBase<WorkspaceRoleRightConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceRoleRightConfigurationCommand"/> class.</summary>
    public WorkspaceRoleRightConfigurationCommand() : base("WorkspaceRoleRight") { }
}
