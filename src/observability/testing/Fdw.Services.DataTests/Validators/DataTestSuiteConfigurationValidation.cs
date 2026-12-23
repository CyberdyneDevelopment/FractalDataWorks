using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.DataTests.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Services.DataTests.Validators;

/// <summary>States that a suite is checked by <see cref="DataTestSuiteConfigurationValidator"/> when it is written.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "DataTestSuiteImplementationConfiguration")]
public sealed class DataTestSuiteConfigurationValidation : ValidatedConfiguration<DataTestSuiteImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataTestSuiteConfigurationValidation"/> class.</summary>
    public DataTestSuiteConfigurationValidation()
        : base("DataTestSuiteImplementationConfiguration", new DataTestSuiteConfigurationValidator())
    {
    }
}
