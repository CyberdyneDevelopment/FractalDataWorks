using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.DataTests.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Services.DataTests.Validators;

/// <summary>States that a row is checked by <see cref="DataTestCaseConfigurationValidator"/> when it is written.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "DataTestCaseConfiguration")]
public sealed class DataTestCaseConfigurationValidation : ValidatedConfiguration<DataTestCaseConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataTestCaseConfigurationValidation"/> class.</summary>
    public DataTestCaseConfigurationValidation()
        : base("DataTestCaseConfiguration", new DataTestCaseConfigurationValidator())
    {
    }
}
