using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.DataTests.Configuration;

namespace Fdw.Services.DataTests.Commands;

/// <summary>The configuration command of the <c>DataTestCase</c> child rows of a data test suite.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "DataTestCase")]
public sealed class DataTestCaseConfigurationCommand : ConfigurationCommandBase<DataTestCaseConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataTestCaseConfigurationCommand"/> class.</summary>
    public DataTestCaseConfigurationCommand() : base("DataTestCase") { }
}
