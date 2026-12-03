using Fdw.Results;
using Fdw.Services.Scheduling.Clients.Abstractions;

namespace Fdw.Services.Scheduling.Clients.Tests.Scenarios;

/// <summary>What one scenario of ScheduleListLeftOut.feature holds between its steps (FDW-8360).</summary>
internal sealed class ScheduleListLeftOutState
{
    /// <summary>The JSON the host answers the list with.</summary>
    public string Body { get; set; } = string.Empty;

    public IGenericResult<IReadOnlyList<ScheduleInfoDto>>? Listed { get; set; }
}
