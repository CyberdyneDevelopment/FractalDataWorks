using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Scheduling.Clients.Abstractions;

namespace Fdw.Services.Scheduling.Tests.Scenarios;

/// <summary>What one scenario of UnreadSchedules.feature holds between its steps (FDW-8360).</summary>
internal sealed class UnreadScheduleState
{
    /// <summary>What the pass, or the list read, answers.</summary>
    public IGenericResult Answer { get; set; } = GenericResult.Success();

    public UnreadSchedulePassLog Log { get; } = new();

    public IReadOnlyList<ScheduleNotFired> NotFired { get; set; } = [];
}
