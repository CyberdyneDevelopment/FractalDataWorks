using Fdw.Collections.Attributes;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Configuration;

namespace Fdw.Services.Data.Commands;

/// <summary>ConfigurationCommands TypeOption for the DataSetFederationOption child configuration.</summary>
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "DataSetFederationOption")]
public sealed class DataSetFederationOptionConfigurationCommand : ConfigurationCommandBase<DataSetFederationOptionConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataSetFederationOptionConfigurationCommand"/> class.</summary>
    public DataSetFederationOptionConfigurationCommand() : base("DataSetFederationOption") { }
}
