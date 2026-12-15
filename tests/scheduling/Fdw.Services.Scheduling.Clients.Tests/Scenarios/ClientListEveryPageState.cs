using Fdw.Results;
using Fdw.Services.Scheduling.Clients.Abstractions;

namespace Fdw.Services.Scheduling.Clients.Tests.Scenarios;

/// <summary>What one scenario of ClientListEveryPage.feature holds between its steps (FDW-8961).</summary>
internal sealed class ClientListEveryPageState
{
    /// <summary>Gets what the scheduler answers, by the request it is asked: the path and query, without the leading slash.</summary>
    public Dictionary<string, string> Answers { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the requests the scheduler was asked, in order.</summary>
    public List<string> Asked { get; } = [];

    public IGenericResult<IReadOnlyList<ScheduleInfoDto>>? Listed { get; set; }
}
