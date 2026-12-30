using System;
using System.Collections.Generic;

namespace Fdw.Services.DataTests.Clients.Models;

/// <summary>One scenario of a data test run.</summary>
public sealed class DataTestScenarioResponse
{
    /// <summary>Gets or sets where the scenario is in the suite, counted from 0.</summary>
    public int Ordinal { get; set; }

    /// <summary>Gets or sets the scenario's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets where the scenario is.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>Gets or sets the Cucumber status, or why it has none; null until the scenario ends.</summary>
    public string? Outcome { get; set; }

    /// <summary>Gets or sets why the scenario did not pass.</summary>
    public string? Reason { get; set; }

    /// <summary>Gets or sets when the scenario started; null for one that has not started or never ran.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Gets or sets when the scenario ended; null until it ends.</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Gets or sets each step, in order; empty until the scenario ends.</summary>
    public IList<DataTestStepResponse> Steps { get; set; } = [];
}
