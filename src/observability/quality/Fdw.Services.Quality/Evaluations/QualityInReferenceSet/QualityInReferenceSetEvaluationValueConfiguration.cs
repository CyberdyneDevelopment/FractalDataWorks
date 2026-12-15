using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Quality.Evaluations.QualityInReferenceSet;

/// <summary>One value an InReferenceSet quality evaluation allows (FDW-9497), a row of workflow.QualityInReferenceSetEvaluationValue.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class QualityInReferenceSetEvaluationValueConfiguration : IGenericConfiguration
{
    /// <inheritdoc/>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the value the field may hold.</summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>Gets or sets what the value means, in the words of whoever stated it.</summary>
    /// <remarks>
    /// Why [NotStored]: the text is a row of the descriptions table under <c>QualityInReferenceSetValue</c>, owned by the evaluation and in the language of the caller's
    /// tenant (FDW-6208), so no column holds it. The evaluation provider writes it with the evaluation and fills it on every read that composes the evaluation.
    /// </remarks>
    [NotStored]
    public string? Description { get; set; }
}
