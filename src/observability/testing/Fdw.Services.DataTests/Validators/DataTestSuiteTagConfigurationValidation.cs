using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.DataTests.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Services.DataTests.Validators;

/// <summary>States that a row is checked by <see cref="DataTestSuiteTagConfigurationValidator"/> when it is written.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "DataTestSuiteTagConfiguration")]
public sealed class DataTestSuiteTagConfigurationValidation : ValidatedConfiguration<DataTestSuiteTagConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataTestSuiteTagConfigurationValidation"/> class.</summary>
    public DataTestSuiteTagConfigurationValidation()
        : base("DataTestSuiteTagConfiguration", new DataTestSuiteTagConfigurationValidator())
    {
    }
}
