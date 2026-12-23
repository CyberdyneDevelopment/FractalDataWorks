using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.DataTests.Configuration;

namespace Fdw.Services.DataTests.Commands;

/// <summary>The configuration command of a data test suite.</summary>
[TypeOption(typeof(ConfigurationCommands), "DataTestSuite")]
public sealed class DataTestSuiteConfigurationCommand : ConfigurationCommandBase<DataTestSuiteImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataTestSuiteConfigurationCommand"/> class.</summary>
    public DataTestSuiteConfigurationCommand() : base("DataTestSuite") { }
}
