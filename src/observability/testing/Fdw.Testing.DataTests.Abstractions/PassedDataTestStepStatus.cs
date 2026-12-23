using Fdw.Collections.Attributes;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The status of a step whose outcome is Passed.</summary>
[TypeOption(typeof(DataTestStepStatuses), "Passed")]
public sealed class PassedDataTestStepStatus : DataTestStepStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="PassedDataTestStepStatus"/> class.</summary>
    public PassedDataTestStepStatus()
        : base("Passed", TestStepResultStatus.PASSED) { }
}
