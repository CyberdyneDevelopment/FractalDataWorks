using Fdw.Collections;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The Cucumber Messages status of a step, keyed by the name of the scenario outcome the runner gives it.</summary>
public interface IDataTestStepStatus : ITypeOption<int, IDataTestStepStatus>
{
    /// <summary>Gets the status a message carries.</summary>
    TestStepResultStatus Status { get; }
}
