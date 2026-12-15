using Fdw.Collections.Attributes;
using Fdw.Services.Quality.Evaluations.QualityInReferenceSet;
using Fdw.Services.Configuration;

namespace Fdw.Services.Quality.Commands;

/// <summary>
/// Gives the table of the QualityInReferenceSetEvaluationValue rows, so the save and read cascade finds the child collection's container (FDW-9492). Without it a read or save of an evaluation
/// that holds such rows fails with NoChildCommandForType.
/// </summary>
[TypeOption(typeof(ConfigurationCommands), "QualityInReferenceSetEvaluationValue")]
public sealed class QualityInReferenceSetEvaluationValueConfigurationCommand : ConfigurationCommandBase<QualityInReferenceSetEvaluationValueConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityInReferenceSetEvaluationValueConfigurationCommand"/> class.</summary>
    public QualityInReferenceSetEvaluationValueConfigurationCommand() : base("QualityInReferenceSetEvaluationValue") { }
}
