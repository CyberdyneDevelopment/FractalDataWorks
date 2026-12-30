using Fdw.Collections.Attributes;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Configuration;

namespace Fdw.Services.Data.Commands;

/// <summary>ConfigurationCommands TypeOption for a data set join's column pair child (FDW-6808).</summary>
/// <remarks>
/// The cascade writes each child through the command registered for its container, and fills <c>DataSetJoinRowId</c> from the key values
/// the join row's write returned.
/// </remarks>
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "DataSetJoinColumn")]
public sealed class DataSetJoinColumnConfigurationCommand : ConfigurationCommandBase<DataSetJoinColumnConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataSetJoinColumnConfigurationCommand"/> class.</summary>
    public DataSetJoinColumnConfigurationCommand() : base("DataSetJoinColumn") { }
}
