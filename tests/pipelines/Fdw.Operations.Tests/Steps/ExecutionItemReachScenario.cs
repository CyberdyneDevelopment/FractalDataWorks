using System;
using System.Collections.Generic;
using Fdw.Operations.Data;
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

    /// <summary>Gets or sets the caller the tracker acts for.</summary>
    public IAuthenticationContext? Caller { get; set; }

    /// <summary>Gets or sets the answer of the last call.</summary>
    public IGenericResult? Last { get; set; }

    /// <summary>Gets or sets how many items the store held before the last call.</summary>
    public int ItemsBefore { get; set; }
}
