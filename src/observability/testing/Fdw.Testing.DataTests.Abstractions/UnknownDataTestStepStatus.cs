using Fdw.Collections.Attributes;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The status of a step whose outcome is Unknown.</summary>
[TypeOption(typeof(DataTestStepStatuses), "Unknown")]
public sealed class UnknownDataTestStepStatus : DataTestStepStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="UnknownDataTestStepStatus"/> class.</summary>
    public UnknownDataTestStepStatus()
        : base("Unknown", TestStepResultStatus.UNKNOWN) { }
}
