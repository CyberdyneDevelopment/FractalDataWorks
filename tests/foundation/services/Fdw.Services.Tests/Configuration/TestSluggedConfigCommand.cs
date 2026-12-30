using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Tests.Configuration;

/// <summary>The commands over the slugged configuration's table (FDW-9992).</summary>
[TypeOption(typeof(ConfigurationCommands), "TestSluggedConfig")]
public sealed class TestSluggedConfigCommand : ConfigurationCommandBase<TestSluggedConfig>
{
    /// <summary>Initializes a new instance of the <see cref="TestSluggedConfigCommand"/> class.</summary>
    public TestSluggedConfigCommand() : base("TestSluggedConfig")
    {
    }
}
