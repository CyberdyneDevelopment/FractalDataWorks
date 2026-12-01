using Fdw.Services.Execution.Abstractions.Messages.Configuration;
using Reqnroll;

namespace Fdw.Services.Execution.Abstractions.Tests.Steps;

/// <summary>The steps of ConfigurationMessages.feature: the messages about a process configuration that is invalid or missing.</summary>
[Binding]
internal sealed class ConfigurationMessageSteps
{
    private readonly MessageScenario _scenario;

    public ConfigurationMessageSteps(MessageScenario scenario) => _scenario = scenario;

    [When("an invalid configuration message is raised with nothing stated")]
    public void InvalidConfigurationRaisedWithNothingStated() => _scenario.Message = new ProcessConfigurationInvalidMessage();

    [When("an invalid configuration message is raised for the process {string}, the process type {string} and the details {string}")]
    public void InvalidConfigurationRaised(string process, string processType, string details)
    {
        if (!StatedArguments.IsGiven(process) && !StatedArguments.IsGiven(details))
            _scenario.Message = new ProcessConfigurationInvalidMessage(processType);
        else if (!StatedArguments.IsGiven(process))
            _scenario.Message = new ProcessConfigurationInvalidMessage(processType, details);
        else if (StatedArguments.IsGiven(details))
            _scenario.Message = new ProcessConfigurationInvalidMessage(process, processType, details);
        else
            throw StatedArguments.NoConstructorTakes();
    }

    [When("a missing configuration message is raised with nothing stated")]
    public void MissingConfigurationRaisedWithNothingStated() => _scenario.Message = new ProcessConfigurationMissingMessage();

    [When("a missing configuration message is raised for the process {string}, the process type {string} and the details {string}")]
    public void MissingConfigurationRaised(string process, string processType, string details)
    {
        if (!StatedArguments.IsGiven(process) && !StatedArguments.IsGiven(details))
            _scenario.Message = new ProcessConfigurationMissingMessage(processType);
        else if (!StatedArguments.IsGiven(process))
            _scenario.Message = new ProcessConfigurationMissingMessage(processType, details);
        else if (StatedArguments.IsGiven(details))
            _scenario.Message = new ProcessConfigurationMissingMessage(process, processType, details);
        else
            throw StatedArguments.NoConstructorTakes();
    }
}
