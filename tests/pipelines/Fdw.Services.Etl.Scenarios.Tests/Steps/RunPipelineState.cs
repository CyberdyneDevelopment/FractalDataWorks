using System;
using System.Collections.Generic;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What one scenario of a refused run made (FDW-11040, FDW-11088).</summary>
internal sealed class RunPipelineState
{
    /// <summary>Gets the pipelines the scenario made, in the order it made them.</summary>
    internal List<string> Pipelines { get; } = [];

    /// <summary>Gets or sets the organization of the pipelines.</summary>
    internal Guid Organization { get; set; }

    /// <summary>Gets or sets the schedule's name.</summary>
    internal string? Schedule { get; set; }

    /// <summary>Gets or sets the webhook's name.</summary>
    internal string? Webhook { get; set; }

    /// <summary>Gets or sets the webhook's secret.</summary>
    internal string? WebhookSecret { get; set; }

    /// <summary>Gets or sets the run the scenario waits for.</summary>
    internal Guid? Execution { get; set; }

    /// <summary>Gets or sets the last answer.</summary>
    internal Answer? Last { get; set; }

    internal Guid Run => Execution ?? throw new InvalidOperationException("The scenario waits for a run before it starts one.");
}
