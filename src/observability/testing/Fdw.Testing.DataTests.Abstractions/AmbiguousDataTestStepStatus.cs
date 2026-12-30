using Fdw.Collections.Attributes;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The status of a step whose outcome is Ambiguous.</summary>
[TypeOption(typeof(DataTestStepStatuses), "Ambiguous")]
public sealed class AmbiguousDataTestStepStatus : DataTestStepStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="AmbiguousDataTestStepStatus"/> class.</summary>
    public AmbiguousDataTestStepStatus()
        : base("Ambiguous", TestStepResultStatus.AMBIGUOUS) { }
}
