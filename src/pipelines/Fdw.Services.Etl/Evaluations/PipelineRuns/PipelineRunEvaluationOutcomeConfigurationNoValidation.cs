using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Etl.Evaluations.PipelineRuns;

/// <summary>States that <see cref="PipelineRunEvaluationOutcomeConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "PipelineRunEvaluationOutcomeConfiguration")]
public sealed class PipelineRunEvaluationOutcomeConfigurationNoValidation : UnvalidatedConfiguration<PipelineRunEvaluationOutcomeConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunEvaluationOutcomeConfigurationNoValidation"/> class.</summary>
    public PipelineRunEvaluationOutcomeConfigurationNoValidation()
        : base("PipelineRunEvaluationOutcomeConfiguration", "A PipelineRun evaluation's outcomes are child rows its type writes from the Outcomes member it read and checked: each a counted PipelineRunOutcomes option. They are never written on their own.")
    {
    }
}
