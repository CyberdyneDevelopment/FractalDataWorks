using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Workspaces.Commands;

/// <summary>ConfigurationCommands TypeOption for the DataWorkspace configuration (FDW-9443): the table the workspaces of that type are kept in.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "DataWorkspaceConfiguration")]
public sealed class DataWorkspaceConfigurationCommand : ConfigurationCommandBase<DataWorkspaceConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataWorkspaceConfigurationCommand"/> class.</summary>
    public DataWorkspaceConfigurationCommand() : base("DataWorkspaceConfiguration") { }
}
