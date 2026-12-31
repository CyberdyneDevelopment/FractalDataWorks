using System;
using System.Linq;
using Fdw.Messages;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Quality.Abstractions.TypeCollections.QualitySeverityTypeOptions;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>
/// Base of the factories of the Quality types (FDW-9497). An evaluation whose severity is not a quality severity, or whose own settings its type refuses, is never built:
/// the refusal is the answer, when it is saved and when it is checked.
/// </summary>
/// <typeparam name="TEvaluator">The type's evaluator.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public abstract class QualityEvaluatorFactoryBase<TEvaluator, TConfiguration> : EvaluatorFactoryBase<TEvaluator, TConfiguration>
    where TEvaluator : IQualityEvaluator
    where TConfiguration : IQualityEvaluationConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="QualityEvaluatorFactoryBase{TEvaluator, TConfiguration}"/> class.</summary>
    /// <param name="logger">The logger.</param>
    protected QualityEvaluatorFactoryBase(ILogger<QualityEvaluatorFactoryBase<TEvaluator, TConfiguration>> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Result<TEvaluator> Create(TConfiguration configuration)
    {
        if (!QualitySeverityTypes.All().Any(severity => string.Equals(severity.Name, configuration.Severity, StringComparison.Ordinal)))
        {
            return Failure.From(QualityEvaluationLog<EvaluatorFactoryBase<TEvaluator, TConfiguration>>.SeverityUnknown(Logger, configuration.Name, configuration.Severity));
        }

        return Refusal(configuration) is { } refused ? Failure.From(refused) : base.Create(configuration);
    }

    /// <summary>Why the type refuses its own settings of an evaluation.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <returns>The refusal; none when the type takes them.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected abstract IGenericMessage? Refusal(TConfiguration configuration);

    /// <summary>The refusal of an evaluation that reads a field and states none.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="field">The field it states.</param>
    /// <returns>The refusal; none when it states a field.</returns>
    [ReturnsResultCodes(22002)]
    protected IGenericMessage? FieldRefusal(TConfiguration configuration, string field) =>
        string.IsNullOrWhiteSpace(field) ? QualityEvaluationLog<EvaluatorFactoryBase<TEvaluator, TConfiguration>>.FieldNotStated(Logger, configuration.Name, configuration.Implementation) : null;

    /// <summary>The refusal of count limits: neither stated, one below 0, or the lowest above the highest.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="lowestSetting">The setting of the lowest count.</param>
    /// <param name="lowest">The lowest count.</param>
    /// <param name="highestSetting">The setting of the highest count.</param>
    /// <param name="highest">The highest count.</param>
    /// <returns>The refusal; none when the limits are sound.</returns>
    [ReturnsResultCodes(22003, 22005, 22013)]
    protected IGenericMessage? CountLimitsRefusal(TConfiguration configuration, string lowestSetting, long? lowest, string highestSetting, long? highest)
    {
        if (lowest is null && highest is null)
        {
            return QualityEvaluationLog<EvaluatorFactoryBase<TEvaluator, TConfiguration>>.LimitsNotStated(Logger, configuration.Name, configuration.Implementation);
        }

        if (lowest is < 0)
        {
            return QualityEvaluationLog<EvaluatorFactoryBase<TEvaluator, TConfiguration>>.CountNegative(Logger, configuration.Name, lowestSetting, lowest.Value);
        }

        if (highest is < 0)
        {
            return QualityEvaluationLog<EvaluatorFactoryBase<TEvaluator, TConfiguration>>.CountNegative(Logger, configuration.Name, highestSetting, highest.Value);
        }

        return lowest is { } low && highest is { } high && low > high
            ? QualityEvaluationLog<EvaluatorFactoryBase<TEvaluator, TConfiguration>>.LimitsReversed(Logger, configuration.Name, low.ToString(System.Globalization.CultureInfo.InvariantCulture), high.ToString(System.Globalization.CultureInfo.InvariantCulture))
            : null;
    }
}
