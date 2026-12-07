using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the DataDevelopmentWorkspace configuration (FDW-9443): the table the workspaces of that type are kept in.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "DataDevelopmentWorkspaceConfiguration")]
public sealed class DataDevelopmentWorkspaceConfigurationCommand : ConfigurationCommandBase<DataDevelopmentWorkspaceConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataDevelopmentWorkspaceConfigurationCommand"/> class.</summary>
    public DataDevelopmentWorkspaceConfigurationCommand() : base("DataDevelopmentWorkspaceConfiguration") { }
}
