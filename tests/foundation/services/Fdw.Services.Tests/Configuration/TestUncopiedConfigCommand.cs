using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Tests.Configuration;

/// <summary>The commands of <see cref="TestUncopiedConfig"/> (FDW-8366).</summary>
[TypeOption(typeof(ConfigurationCommands), "TestUncopiedConfig")]
public sealed class TestUncopiedConfigCommand : ConfigurationCommandBase<TestUncopiedConfig>
{
    /// <summary>Initializes a new instance of the <see cref="TestUncopiedConfigCommand"/> class.</summary>
    public TestUncopiedConfigCommand()
        : base("TestUncopiedConfig")
    {
    }
}
