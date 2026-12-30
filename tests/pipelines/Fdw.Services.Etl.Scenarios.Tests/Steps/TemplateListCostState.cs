using System.Collections.Generic;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What one scenario of TemplateListCost.feature made on the host (FDW-8840).</summary>
internal sealed class TemplateListCostState
{
    /// <summary>Gets the names of the pipelines the scenario added to reach the size it measures.</summary>
    internal List<string> Filler { get; } = [];

    /// <summary>Gets or sets the name of the template the scenario saved last.</summary>
    internal string? Template { get; set; }

    /// <summary>Gets the name of the template saved last, which a step after its creation needs.</summary>
    internal string Last => Template ?? throw new System.InvalidOperationException("The scenario uses its template before it saved one.");
}
