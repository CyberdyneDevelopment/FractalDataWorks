using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityRowCountInRange;

/// <summary>The evaluator of a RowCountInRange quality evaluation (FDW-9497): The number of rows the data set holds must be within the limits.</summary>
public sealed class QualityRowCountInRangeEvaluator : QualityEvaluatorBase<QualityRowCountInRangeEvaluationConfiguration>
{
    /// <summary>What the check measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields = [QualityFacts.RowCountField];

    /// <summary>Initializes a new instance of the <see cref="QualityRowCountInRangeEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public QualityRowCountInRangeEvaluator(QualityRowCountInRangeEvaluationConfiguration configuration, ILogger<QualityRowCountInRangeEvaluator> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    protected override QualityVerdict Judge(DataSetRead subject) =>
        OfWhole(subject, !(subject.RowCount < Configuration.MinRows) && !(subject.RowCount > Configuration.MaxRows));
}
