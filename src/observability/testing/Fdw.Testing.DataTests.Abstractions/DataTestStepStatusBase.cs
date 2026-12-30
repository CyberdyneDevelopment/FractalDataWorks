using Fdw.Collections;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Base of the step statuses.</summary>
public abstract class DataTestStepStatusBase : TypeOptionBase<DataTestStepStatusBase>, IDataTestStepStatus
{
    /// <summary>Initializes a new instance of the <see cref="DataTestStepStatusBase"/> class.</summary>
    /// <param name="name">The name of the scenario outcome.</param>
    /// <param name="status">The status a message carries.</param>
    protected DataTestStepStatusBase(string name, TestStepResultStatus status)
        : base(name)
    {
        Status = status;
    }

    /// <inheritdoc/>
    public TestStepResultStatus Status { get; }
}
