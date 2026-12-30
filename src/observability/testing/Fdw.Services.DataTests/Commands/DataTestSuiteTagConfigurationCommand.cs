using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.DataTests.Configuration;

namespace Fdw.Services.DataTests.Commands;

/// <summary>The configuration command of the <c>DataTestSuiteTag</c> child rows of a data test suite.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "DataTestSuiteTag")]
public sealed class DataTestSuiteTagConfigurationCommand : ConfigurationCommandBase<DataTestSuiteTagConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataTestSuiteTagConfigurationCommand"/> class.</summary>
    public DataTestSuiteTagConfigurationCommand() : base("DataTestSuiteTag") { }
}
