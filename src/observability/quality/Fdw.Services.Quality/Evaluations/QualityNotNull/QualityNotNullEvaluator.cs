using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityNotNull;

/// <summary>The evaluator of a NotNull quality evaluation (FDW-9497): Rows whose field is missing, null or blank break the check.</summary>
public sealed class QualityNotNullEvaluator : QualityEvaluatorBase<QualityNotNullEvaluationConfiguration>
{
    /// <summary>What the check measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields = QualityFacts.RowsAndViolations("Rows where the field is missing, null or blank.");

    /// <summary>Initializes a new instance of the <see cref="QualityNotNullEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public QualityNotNullEvaluator(QualityNotNullEvaluationConfiguration configuration, ILogger<QualityNotNullEvaluator> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    protected override QualityVerdict Judge(DataSetRead subject) =>
        OfRows(subject, subject.Rows.Count(row => QualityRowValues.IsBlank(row, Configuration.FieldName)));
}
