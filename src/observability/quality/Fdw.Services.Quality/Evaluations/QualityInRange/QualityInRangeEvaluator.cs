using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityInRange;

/// <summary>The evaluator of a InRange quality evaluation (FDW-9497): Rows whose field is not a number, or is below the lowest or above the highest allowed value, break the check.</summary>
public sealed class QualityInRangeEvaluator : QualityEvaluatorBase<QualityInRangeEvaluationConfiguration>
{
    /// <summary>What the check measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields = QualityFacts.RowsAndViolations("Rows where the field is not a number, or is outside the allowed range.");

    /// <summary>Initializes a new instance of the <see cref="QualityInRangeEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public QualityInRangeEvaluator(QualityInRangeEvaluationConfiguration configuration, ILogger<QualityInRangeEvaluator> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    protected override QualityVerdict Judge(DataSetRead subject)
    {
        // The factory refused limits that are not numbers, so both read here.
        QualityRowValues.TryLimit(Configuration.MinValue, out var lowest);
        QualityRowValues.TryLimit(Configuration.MaxValue, out var highest);
        return OfRows(subject, subject.Rows.Count(row => QualityRowValues.NumberOf(row, Configuration.FieldName) is not { } number
            || (lowest is { } low && number < low) || (highest is { } high && number > high)));
    }
}
