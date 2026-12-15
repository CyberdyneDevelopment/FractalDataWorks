using Fdw.Collections.Attributes;
using Fdw.Services.Etl.Evaluations.PipelineRuns;
using Fdw.Services.Configuration;

namespace Fdw.Services.Etl.Commands;

/// <summary>
/// Gives the table of the PipelineRunEvaluationOutcome rows, so the save and read cascade finds the child collection's container (FDW-9492). Without it a read or save of an evaluation
/// that holds such rows fails with NoChildCommandForType.
/// </summary>
[TypeOption(typeof(ConfigurationCommands), "PipelineRunEvaluationOutcome")]
public sealed class PipelineRunEvaluationOutcomeConfigurationCommand : ConfigurationCommandBase<PipelineRunEvaluationOutcomeConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunEvaluationOutcomeConfigurationCommand"/> class.</summary>
    public PipelineRunEvaluationOutcomeConfigurationCommand() : base("PipelineRunEvaluationOutcome") { }
}
