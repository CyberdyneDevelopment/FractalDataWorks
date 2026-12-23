using Fdw.Collections.Attributes;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The status of a step whose outcome is Failed.</summary>
[TypeOption(typeof(DataTestStepStatuses), "Failed")]
public sealed class FailedDataTestStepStatus : DataTestStepStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="FailedDataTestStepStatus"/> class.</summary>
    public FailedDataTestStepStatus()
        : base("Failed", TestStepResultStatus.FAILED) { }
}
