using System.Globalization;
using Fdw.Services.Execution.Abstractions.Messages.Process;
using Reqnroll;

namespace Fdw.Services.Execution.Abstractions.Tests.Steps;

/// <summary>The steps of ProcessMessages.feature: the messages about one process that failed, timed out, was asked to cancel or could not change state.</summary>
[Binding]
internal sealed class ProcessMessageSteps
{
    private readonly MessageScenario _scenario;

    public ProcessMessageSteps(MessageScenario scenario) => _scenario = scenario;

    [When("a process failure message is raised with nothing stated")]
    public void ProcessFailureRaisedWithNothingStated() => _scenario.Message = new ProcessExecutionFailedMessage();

    [When("a process failure message is raised for the process {string}, the operation {string} and the error {string}")]
    public void ProcessFailureRaised(string process, string operation, string error)
    {
        if (!StatedArguments.IsGiven(operation) && !StatedArguments.IsGiven(error))
            _scenario.Message = new ProcessExecutionFailedMessage(process);
        else if (!StatedArguments.IsGiven(operation))
            _scenario.Message = new ProcessExecutionFailedMessage(process, error);
        else if (StatedArguments.IsGiven(error))
            _scenario.Message = new ProcessExecutionFailedMessage(process, operation, error);
        else
            throw StatedArguments.NoConstructorTakes();
    }

    [When("a process timeout message is raised with nothing stated")]
    public void ProcessTimeoutRaisedWithNothingStated() => _scenario.Message = new ProcessTimeoutMessage();

    [When("a process timeout message is raised for the process {string}, the operation {string} and the timeout in seconds {string}")]
    public void ProcessTimeoutRaised(string process, string operation, string seconds)
    {
        if (!StatedArguments.IsGiven(operation) && !StatedArguments.IsGiven(seconds))
            _scenario.Message = new ProcessTimeoutMessage(process);
        else if (!StatedArguments.IsGiven(operation))
            _scenario.Message = new ProcessTimeoutMessage(process, int.Parse(seconds, CultureInfo.InvariantCulture));
        else if (StatedArguments.IsGiven(seconds))
            _scenario.Message = new ProcessTimeoutMessage(process, operation, int.Parse(seconds, CultureInfo.InvariantCulture));
        else
            throw StatedArguments.NoConstructorTakes();
    }

    [When("a process cancellation message is raised with nothing stated")]
    public void ProcessCancellationRaisedWithNothingStated() => _scenario.Message = new ProcessCancellationRequestedMessage();

    [When("a process cancellation message is raised for the process {string}, the operation {string} and the reason {string}")]
    public void ProcessCancellationRaised(string process, string operation, string reason)
    {
        if (!StatedArguments.IsGiven(operation) && !StatedArguments.IsGiven(reason))
            _scenario.Message = new ProcessCancellationRequestedMessage(process);
        else if (!StatedArguments.IsGiven(operation))
            _scenario.Message = new ProcessCancellationRequestedMessage(process, reason);
        else if (StatedArguments.IsGiven(reason))
            _scenario.Message = new ProcessCancellationRequestedMessage(process, operation, reason);
        else
            throw StatedArguments.NoConstructorTakes();
    }

    [When("a process state transition failure message is raised with nothing stated")]
    public void ProcessStateTransitionFailureRaisedWithNothingStated() => _scenario.Message = new ProcessStateTransitionFailedMessage();

    [When("a process state transition failure message is raised for the process {string}, the state it was in {string}, the state it was to enter {string} and the reason {string}")]
    public void ProcessStateTransitionFailureRaised(string process, string from, string to, string reason)
    {
        if (!StatedArguments.IsGiven(from) && !StatedArguments.IsGiven(to) && !StatedArguments.IsGiven(reason))
            _scenario.Message = new ProcessStateTransitionFailedMessage(process);
        else if (StatedArguments.IsGiven(from) && StatedArguments.IsGiven(to) && !StatedArguments.IsGiven(reason))
            _scenario.Message = new ProcessStateTransitionFailedMessage(process, from, to);
        else if (StatedArguments.IsGiven(from) && StatedArguments.IsGiven(to))
            _scenario.Message = new ProcessStateTransitionFailedMessage(process, from, to, reason);
        else
            throw StatedArguments.NoConstructorTakes();
    }
}
