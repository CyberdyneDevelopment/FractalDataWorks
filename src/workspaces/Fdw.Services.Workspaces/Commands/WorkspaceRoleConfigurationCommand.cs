using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the WorkspaceRole child configuration.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "WorkspaceRole")]
public sealed class WorkspaceRoleConfigurationCommand : ConfigurationCommandBase<WorkspaceRoleConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceRoleConfigurationCommand"/> class.</summary>
    public WorkspaceRoleConfigurationCommand() : base("WorkspaceRole") { }
}
