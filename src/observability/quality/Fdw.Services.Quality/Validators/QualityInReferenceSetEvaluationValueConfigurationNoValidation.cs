using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Quality.Evaluations.QualityInReferenceSet;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Quality.Validators;

/// <summary>States that <see cref="QualityInReferenceSetEvaluationValueConfiguration"/> has no validator, and why (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "QualityInReferenceSetEvaluationValueConfiguration")]
public sealed class QualityInReferenceSetEvaluationValueConfigurationNoValidation : UnvalidatedConfiguration<QualityInReferenceSetEvaluationValueConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityInReferenceSetEvaluationValueConfigurationNoValidation"/> class.</summary>
    public QualityInReferenceSetEvaluationValueConfigurationNoValidation()
        : base("QualityInReferenceSetEvaluationValueConfiguration", "An in-reference-set evaluation's allowed values are child rows its type writes from the Values member it read and checked: at least one value, required. They are never written on their own.")
    {
    }
}
