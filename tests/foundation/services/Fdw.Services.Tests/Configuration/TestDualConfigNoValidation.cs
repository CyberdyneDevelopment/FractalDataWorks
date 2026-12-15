using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Tests.Configuration;

/// <summary>States that the test stand-in <see cref="DefaultConfigurationProviderTests.TestDualConfig"/> needs no validator (FDW-8366).</summary>
[TypeOption(typeof(ConfigurationValidators), "TestDualConfig")]
public sealed class TestDualConfigNoValidation : UnvalidatedConfiguration<DefaultConfigurationProviderTests.TestDualConfig>
{
    /// <summary>Initializes a new instance of the <see cref="TestDualConfigNoValidation"/> class.</summary>
    public TestDualConfigNoValidation()
        : base("TestDualConfig", "A test stand-in; the stored change tests check which values are written, not what a record may hold.")
    {
    }
}
