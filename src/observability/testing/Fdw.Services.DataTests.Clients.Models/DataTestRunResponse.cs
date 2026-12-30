using System;
using System.Collections.Generic;

namespace Fdw.Services.DataTests.Clients.Models;

/// <summary>A data test run, running or ended.</summary>
public sealed class DataTestRunResponse
{
    /// <summary>Gets or sets the run's id.</summary>
    public Guid RunId { get; set; }

    /// <summary>Gets or sets the suite that was run.</summary>
    public string SuiteName { get; set; } = string.Empty;

    /// <summary>Gets or sets where the run is, for example <c>Running</c> or <c>Failed</c>.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>Gets or sets when the run started.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Gets or sets when the run ended; null while it runs.</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Gets or sets why the run itself failed; null when it did not.</summary>
    public string? ResultMessage { get; set; }

    /// <summary>Gets or sets the scenarios recorded so far, in the suite's order.</summary>
    public IList<DataTestScenarioResponse> Scenarios { get; set; } = [];
}
