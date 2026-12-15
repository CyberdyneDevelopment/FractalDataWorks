using Fdw.Messages;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations.QualityInReferenceSet;

/// <summary>The factory of the InReferenceSet quality evaluator (FDW-9497); it refuses an evaluation whose settings the check cannot use.</summary>
public sealed class QualityInReferenceSetEvaluatorFactory : QualityEvaluatorFactoryBase<QualityInReferenceSetEvaluator, QualityInReferenceSetEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="QualityInReferenceSetEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public QualityInReferenceSetEvaluatorFactory(ILogger<QualityInReferenceSetEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    protected override IGenericMessage? Refusal(QualityInReferenceSetEvaluationConfiguration configuration)
    {
        if (FieldRefusal(configuration, configuration.FieldName) is { } field)
        {
            return field;
        }

        return configuration.Values.Count == 0 ? QualityEvaluationLog.ReferenceValuesNotStated(Logger, configuration.Name) : null;
    }

    /// <inheritdoc/>
    protected override QualityInReferenceSetEvaluator Build(QualityInReferenceSetEvaluationConfiguration configuration) => new(configuration, Logger);
}
