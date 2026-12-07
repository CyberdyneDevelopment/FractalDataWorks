using Fdw.Operations.Clients.Models;
using Fdw.Results;

namespace Fdw.Operations.Clients.Tests.Scenarios;

/// <summary>What one scenario of AuditPageRead.feature holds between its steps (FDW-8961).</summary>
internal sealed class AuditPageReadState
{
    /// <summary>Gets or sets the JSON the host answers the audit read with.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Gets the requests the host was asked, in order.</summary>
    public List<string> Asked { get; } = [];

    public IGenericResult<IReadOnlyList<AuditRecordPayload>>? Listed { get; set; }

    public IGenericResult<IReadOnlyList<ExecutionSummaryPayload>>? ListedExecutions { get; set; }
}
