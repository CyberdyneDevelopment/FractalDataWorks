using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityCustomExpression;

/// <summary>The evaluator of a CustomExpression quality evaluation (FDW-9497): An expression each row is read against; no evaluator reads expressions yet, so every check answers not judged.</summary>
public sealed class QualityCustomExpressionEvaluator : QualityEvaluatorBase<QualityCustomExpressionEvaluationConfiguration>
{
    /// <summary>What the check measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields = [QualityFacts.RowCountField];

    /// <summary>Initializes a new instance of the <see cref="QualityCustomExpressionEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public QualityCustomExpressionEvaluator(QualityCustomExpressionEvaluationConfiguration configuration, ILogger<QualityCustomExpressionEvaluator> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    protected override QualityVerdict Judge(DataSetRead subject) =>
        NotJudged(subject, NotJudgedReasons.ByName("ExpressionNotSupported"), "no evaluator reads a CustomExpression yet");
}
