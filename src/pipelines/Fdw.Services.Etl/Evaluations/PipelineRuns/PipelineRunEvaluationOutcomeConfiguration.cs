using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Etl.Evaluations.PipelineRuns;

/// <summary>One outcome a PipelineRun evaluation counts as a failure (FDW-9496), workflow.PipelineRunEvaluationOutcome.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class PipelineRunEvaluationOutcomeConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the unique identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the outcome, the name of an option of <c>PipelineRunOutcomes</c> that a run is counted by: Failed or TimedOut.</summary>
    public string Outcome { get; set; } = string.Empty;
}
