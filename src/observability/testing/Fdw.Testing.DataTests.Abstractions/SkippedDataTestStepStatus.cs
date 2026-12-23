using Fdw.Collections.Attributes;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The status of a step whose outcome is Skipped.</summary>
[TypeOption(typeof(DataTestStepStatuses), "Skipped")]
public sealed class SkippedDataTestStepStatus : DataTestStepStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="SkippedDataTestStepStatus"/> class.</summary>
    public SkippedDataTestStepStatus()
        : base("Skipped", TestStepResultStatus.SKIPPED) { }
}
