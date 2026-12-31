using System;
using System.Collections.Generic;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Tests.Shared;

namespace Fdw.Operations.Tests.Steps;

/// <summary>What one scenario of ExecutionItemReach.feature holds: the store, the items by name, the caller and the last answer.</summary>
internal sealed class ExecutionItemReachScenario
{
    /// <summary>Gets the operational store the tracker reads and writes.</summary>
    public ExecutionItemMemoryStore Store { get; } = new();

    /// <summary>Gets the items recorded before the scenario, by the name the feature gives them.</summary>
    public Dictionary<string, ExecutionItem> Items { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the server settings and memberships the reach is read from; the member the callers speak of is a global member.</summary>
    public ExecutionReachStore Reach { get; } = new() { GlobalMembers = { ExecutionItemReachSteps.Member } };

    /// <summary>Gets what the reach wrote to the log.</summary>
    public ExecutionReachLog Log { get; } = new();

    /// <summary>Gets or sets the reach among rows that are not execution items, as last asked.</summary>
    public ExecutionTenantScope? RowsReach { get; set; }

    /// <summary>Gets or sets the caller the tracker acts for.</summary>
    public IAuthenticationContext? Caller { get; set; }

    /// <summary>Gets or sets the answer of the last call.</summary>
    public Result? Last { get; set; }

    /// <summary>Gets or sets the events the last read of an item's events gave, with their value; <see cref="Last"/> holds its outcome.</summary>
    public Result<IReadOnlyList<Fdw.Operations.Abstractions.Execution.IExecutionEvent>>? Events { get; set; }

    /// <summary>Gets or sets how many items the store held before the last call.</summary>
    public int ItemsBefore { get; set; }
}
