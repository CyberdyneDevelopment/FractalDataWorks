using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityNullPercentageBelow;

/// <summary>The evaluator of a NullPercentageBelow quality evaluation (FDW-9497): The share of rows whose field is missing, null or blank must be at most the highest allowed share.</summary>
public sealed class QualityNullPercentageBelowEvaluator : QualityEvaluatorBase<QualityNullPercentageBelowEvaluationConfiguration>
{
    /// <summary>What the check measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields = [QualityFacts.RowCountField, new EvaluationField(QualityFacts.NullPercentage, EvaluationValueKinds.ByName("Number"), "percent", "The share of rows where the field is missing, null or blank, 0 to 100.")];

    /// <summary>Initializes a new instance of the <see cref="QualityNullPercentageBelowEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public QualityNullPercentageBelowEvaluator(QualityNullPercentageBelowEvaluationConfiguration configuration, ILogger<QualityNullPercentageBelowEvaluator> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    protected override QualityVerdict Judge(DataSetRead subject)
    {
        if (subject.Rows.Count == 0)
        {
            return NotJudged(subject, NotJudgedReasons.ByName("NoRowsToMeasure"), "the data set holds no rows");
        }

        var share = 100d * subject.Rows.Count(row => QualityRowValues.IsBlank(row, Configuration.FieldName)) / subject.Rows.Count;
        return OfWhole(subject, share <= Configuration.MaxPercentage, (QualityFacts.NullPercentage, share));
    }
}
