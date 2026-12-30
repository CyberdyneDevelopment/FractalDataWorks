using Fdw.Services.Execution.Abstractions.Messages;

namespace Fdw.Services.Execution.Abstractions.Tests.Steps;

/// <summary>What one scenario holds between its steps: the message that was raised. Reqnroll hands the same instance to every step class of a scenario.</summary>
internal sealed class MessageScenario
{
    public ExecutionMessage? Message { get; set; }
}
