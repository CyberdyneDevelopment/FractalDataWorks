using Fdw.Collections.Attributes;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The status of a step whose outcome is Pending.</summary>
[TypeOption(typeof(DataTestStepStatuses), "Pending")]
public sealed class PendingDataTestStepStatus : DataTestStepStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="PendingDataTestStepStatus"/> class.</summary>
    public PendingDataTestStepStatus()
        : base("Pending", TestStepResultStatus.PENDING) { }
}
