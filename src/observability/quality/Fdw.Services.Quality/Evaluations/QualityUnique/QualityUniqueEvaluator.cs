using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityUnique;

/// <summary>The evaluator of a Unique quality evaluation (FDW-9497): Rows whose field repeats a value another row holds break the check; a row with no value is not counted.</summary>
public sealed class QualityUniqueEvaluator : QualityEvaluatorBase<QualityUniqueEvaluationConfiguration>
{
    /// <summary>What the check measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields = QualityFacts.RowsAndViolations("Rows that repeat a value an earlier row holds in the field.");

    /// <summary>Initializes a new instance of the <see cref="QualityUniqueEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public QualityUniqueEvaluator(QualityUniqueEvaluationConfiguration configuration, ILogger<QualityUniqueEvaluator> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    protected override QualityVerdict Judge(DataSetRead subject)
    {
        var values = subject.Rows.Select(row => QualityRowValues.TextOf(row, Configuration.FieldName)).OfType<string>().ToList();
        return OfRows(subject, values.Count - values.Distinct(System.StringComparer.Ordinal).Count());
    }
}
