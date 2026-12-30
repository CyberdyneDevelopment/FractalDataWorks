using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the workspace configuration.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "WorkspaceConfiguration")]
public sealed class WorkspaceConfigurationCommand : ConfigurationCommandBase<WorkspaceConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceConfigurationCommand"/> class.</summary>
    public WorkspaceConfigurationCommand() : base("WorkspaceConfiguration") { }
}
