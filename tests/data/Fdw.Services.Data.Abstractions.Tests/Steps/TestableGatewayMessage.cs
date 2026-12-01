using Fdw.Messages;
using Fdw.Services.Data.Abstractions.Messages;

namespace Fdw.Services.Data.Abstractions.Tests.Steps;

/// <summary>A message built directly on the data gateway base, whose constructor only its subclasses can call.</summary>
internal sealed class TestableGatewayMessage : DataGatewayMessage
{
    public TestableGatewayMessage(int id, string name, MessageSeverity severity, string message, string? code = null)
        : base(id, name, severity, message, code)
    {
    }
}
