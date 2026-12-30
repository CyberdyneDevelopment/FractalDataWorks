using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityInReferenceSet;

/// <summary>The evaluator of a InReferenceSet quality evaluation (FDW-9497): Rows whose field is not one of the allowed values break the check.</summary>
public sealed class QualityInReferenceSetEvaluator : QualityEvaluatorBase<QualityInReferenceSetEvaluationConfiguration>
{
    /// <summary>What the check measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields = QualityFacts.RowsAndViolations("Rows where the field is not one of the allowed values.");

    /// <summary>Initializes a new instance of the <see cref="QualityInReferenceSetEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public QualityInReferenceSetEvaluator(QualityInReferenceSetEvaluationConfiguration configuration, ILogger<QualityInReferenceSetEvaluator> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    protected override QualityVerdict Judge(DataSetRead subject)
    {
        var allowed = Configuration.Values.Select(value => value.Value).ToHashSet(System.StringComparer.Ordinal);
        return OfRows(subject, subject.Rows.Count(row => QualityRowValues.TextOf(row, Configuration.FieldName) is not { } text || !allowed.Contains(text)));
    }
}
