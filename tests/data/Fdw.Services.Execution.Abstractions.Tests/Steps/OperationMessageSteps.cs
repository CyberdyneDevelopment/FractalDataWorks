using System.Globalization;
using Fdw.Services.Execution.Abstractions.Messages.Execution;
using Reqnroll;

namespace Fdw.Services.Execution.Abstractions.Tests.Steps;

/// <summary>The steps of OperationMessages.feature: the messages about one operation that failed, completed, started or is not supported.</summary>
[Binding]
internal sealed class OperationMessageSteps
{
    private readonly MessageScenario _scenario;

    public OperationMessageSteps(MessageScenario scenario) => _scenario = scenario;

    [When("an operation failure message is raised with nothing stated")]
    public void OperationFailureRaisedWithNothingStated() => _scenario.Message = new OperationExecutionFailedMessage();

    [When("an operation failure message is raised for the operation {string}, the process {string} and the error {string}")]
    public void OperationFailureRaised(string operation, string process, string error)
    {
        if (!StatedArguments.IsGiven(process) && !StatedArguments.IsGiven(error))
            _scenario.Message = new OperationExecutionFailedMessage(operation);
        else if (!StatedArguments.IsGiven(process))
            _scenario.Message = new OperationExecutionFailedMessage(operation, error);
        else if (StatedArguments.IsGiven(error))
            _scenario.Message = new OperationExecutionFailedMessage(operation, process, error);
        else
            throw StatedArguments.NoConstructorTakes();
    }

    [When("an operation completion message is raised with nothing stated")]
    public void OperationCompletionRaisedWithNothingStated() => _scenario.Message = new OperationExecutionCompletedMessage();

    [When("an operation completion message is raised for the operation {string}, the process {string} and the duration in milliseconds {string}")]
    public void OperationCompletionRaised(string operation, string process, string duration)
    {
        if (!StatedArguments.IsGiven(process) && !StatedArguments.IsGiven(duration))
            _scenario.Message = new OperationExecutionCompletedMessage(operation);
        else if (StatedArguments.IsGiven(process) && !StatedArguments.IsGiven(duration))
            _scenario.Message = new OperationExecutionCompletedMessage(operation, process);
        else if (StatedArguments.IsGiven(process))
            _scenario.Message = new OperationExecutionCompletedMessage(operation, process, long.Parse(duration, CultureInfo.InvariantCulture));
        else
            throw StatedArguments.NoConstructorTakes();
    }

    [When("an operation start message is raised with nothing stated")]
    public void OperationStartRaisedWithNothingStated() => _scenario.Message = new OperationExecutionStartedMessage();

    [When("an operation start message is raised for the operation {string}, the process {string} and the process type {string}")]
    public void OperationStartRaised(string operation, string process, string processType)
    {
        if (!StatedArguments.IsGiven(process) && !StatedArguments.IsGiven(processType))
            _scenario.Message = new OperationExecutionStartedMessage(operation);
        else if (StatedArguments.IsGiven(process) && !StatedArguments.IsGiven(processType))
            _scenario.Message = new OperationExecutionStartedMessage(operation, process);
        else if (StatedArguments.IsGiven(process))
            _scenario.Message = new OperationExecutionStartedMessage(operation, process, processType);
        else
            throw StatedArguments.NoConstructorTakes();
    }

    [When("an operation not supported message is raised with nothing stated")]
    public void OperationNotSupportedRaisedWithNothingStated() => _scenario.Message = new OperationNotSupportedMessage();

    [When("an operation not supported message is raised for the operation {string}, the process {string} and the process type {string}")]
    public void OperationNotSupportedRaised(string operation, string process, string processType)
    {
        if (!StatedArguments.IsGiven(process) && !StatedArguments.IsGiven(processType))
            _scenario.Message = new OperationNotSupportedMessage(operation);
        else if (!StatedArguments.IsGiven(process))
            _scenario.Message = new OperationNotSupportedMessage(operation, processType);
        else if (StatedArguments.IsGiven(processType))
            _scenario.Message = new OperationNotSupportedMessage(operation, process, processType);
        else
            throw StatedArguments.NoConstructorTakes();
    }
}
