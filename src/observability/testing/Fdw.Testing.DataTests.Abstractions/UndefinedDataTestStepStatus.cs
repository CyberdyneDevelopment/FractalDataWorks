using Fdw.Collections.Attributes;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The status of a step whose outcome is Undefined.</summary>
[TypeOption(typeof(DataTestStepStatuses), "Undefined")]
public sealed class UndefinedDataTestStepStatus : DataTestStepStatusBase
{
    /// <summary>Initializes a new instance of the <see cref="UndefinedDataTestStepStatus"/> class.</summary>
    public UndefinedDataTestStepStatus()
        : base("Undefined", TestStepResultStatus.UNDEFINED) { }
}
