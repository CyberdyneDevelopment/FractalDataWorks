using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Tests.Configuration;

/// <summary>States that the test stand-in <see cref="TestSluggedConfig"/> needs no validator (FDW-8366).</summary>
[TypeOption(typeof(ConfigurationValidators), "TestSluggedConfig")]
public sealed class TestSluggedConfigNoValidation : UnvalidatedConfiguration<TestSluggedConfig>
{
    /// <summary>Initializes a new instance of the <see cref="TestSluggedConfigNoValidation"/> class.</summary>
    public TestSluggedConfigNoValidation()
        : base("TestSluggedConfig", "A test stand-in; the name-or-slug tests check which member a text finds, not what a record may hold.")
    {
    }
}
