using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What the workflow trigger scenario (FDW-9167) sent and was answered.</summary>
internal sealed class WorkflowTriggerState
{
    /// <summary>Gets or sets the made-up name the scenario started a workflow under; null until it did.</summary>
    internal string? Name { get; set; }

    /// <summary>Gets or sets the answer of the route; null until the scenario asked.</summary>
    internal Answer? Last { get; set; }

    /// <summary>Gets the answer of the route, which a step that checks it needs.</summary>
    internal Answer Answered => Last ?? throw new InvalidOperationException("The scenario checks the answer before it asked for one.");
}
