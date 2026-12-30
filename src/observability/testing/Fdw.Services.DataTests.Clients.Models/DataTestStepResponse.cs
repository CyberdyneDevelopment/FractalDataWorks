using System;

namespace Fdw.Services.DataTests.Clients.Models;

/// <summary>One step of a scenario of a data test run.</summary>
public sealed class DataTestStepResponse
{
    /// <summary>Gets or sets where the step is in the scenario, counted from 0.</summary>
    public int Ordinal { get; set; }

    /// <summary>Gets or sets the step's text.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets the Cucumber status of the step.</summary>
    public string? Outcome { get; set; }

    /// <summary>Gets or sets why the step did not pass.</summary>
    public string? Reason { get; set; }

    /// <summary>Gets or sets when the run reached the step; null for a run recorded without times.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Gets or sets how long the step ran, zero for one that did not run; null for a run recorded without times.</summary>
    public TimeSpan? Duration { get; set; }
}
