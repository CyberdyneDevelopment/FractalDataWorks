using Fdw.Messages;
using Fdw.Services.Execution.Abstractions.Messages;

namespace Fdw.Services.Execution.Abstractions.Tests.Steps;

/// <summary>A message built directly on the execution base, which has no constructor anyone outside its subclasses can call.</summary>
internal sealed class TestableExecutionMessage : ExecutionMessage
{
    public TestableExecutionMessage(int id, string name, MessageSeverity severity, string messageText, string? code = null, string? category = null)
        : base(id, name, severity, messageText, code, category)
    {
    }
}
