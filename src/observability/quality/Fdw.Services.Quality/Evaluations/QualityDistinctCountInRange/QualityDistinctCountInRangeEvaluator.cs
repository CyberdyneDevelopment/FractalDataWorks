using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityDistinctCountInRange;

/// <summary>The evaluator of a DistinctCountInRange quality evaluation (FDW-9497): The number of distinct values the field holds must be within the limits.</summary>
public sealed class QualityDistinctCountInRangeEvaluator : QualityEvaluatorBase<QualityDistinctCountInRangeEvaluationConfiguration>
{
    /// <summary>What the check measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields = [QualityFacts.RowCountField, new EvaluationField(QualityFacts.DistinctCount, EvaluationValueKinds.ByName("Count"), "values", "How many distinct values the field holds; a row with no value is not counted.")];

    /// <summary>Initializes a new instance of the <see cref="QualityDistinctCountInRangeEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public QualityDistinctCountInRangeEvaluator(QualityDistinctCountInRangeEvaluationConfiguration configuration, ILogger<QualityDistinctCountInRangeEvaluator> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    protected override QualityVerdict Judge(DataSetRead subject)
    {
        var distinct = subject.Rows.Select(row => QualityRowValues.TextOf(row, Configuration.FieldName)).OfType<string>().Distinct(System.StringComparer.Ordinal).LongCount();
        return OfWhole(subject, !(distinct < Configuration.MinCount) && !(distinct > Configuration.MaxCount), (QualityFacts.DistinctCount, distinct));
    }
}
