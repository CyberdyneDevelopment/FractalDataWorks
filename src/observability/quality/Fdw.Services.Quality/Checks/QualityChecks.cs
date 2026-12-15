using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Operations;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Quality.Evaluations;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Quality.Checks;

/// <summary>Default <see cref="IQualityChecks"/>: the evaluations of the Quality types and the links that attach them to data sets (FDW-9497, FDW-9867).</summary>
public sealed class QualityChecks : IQualityChecks
{
    private const string DataSetKind = "DataSet";

    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly IEvaluationLinks _links;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IEvaluationServiceProvider _evaluators;
    private readonly IEvaluations<DataSetRead> _runner;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="QualityChecks"/> class.</summary>
    /// <param name="evaluations">The evaluations.</param>
    /// <param name="links">Which data sets they are attached to.</param>
    /// <param name="dataSets">The data sets.</param>
    /// <param name="evaluators">Builds each evaluation's evaluator.</param>
    /// <param name="runner">Judges the rules an evaluation states.</param>
    /// <param name="logger">The logger.</param>
    public QualityChecks(
        IEvaluationConfigurationProvider evaluations,
        IEvaluationLinks links,
        IDataSetConfigurationProvider dataSets,
        IEvaluationServiceProvider evaluators,
        IEvaluations<DataSetRead> runner,
        ILogger<QualityChecks>? logger = null)
    {
        _evaluations = evaluations;
        _links = links;
        _dataSets = dataSets;
        _evaluators = evaluators;
        _runner = runner;
        _logger = logger ?? NullLogger<QualityChecks>.Instance;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<QualityCheckTarget>>> OnDataSet(Guid dataSetId, CancellationToken cancellationToken = default)
    {
        var dataSet = await _dataSets.Get(dataSetId, cancellationToken).ConfigureAwait(false);
        if (dataSet.IsFailure)
        {
            return dataSet.ToNewResult<IReadOnlyList<QualityCheckTarget>>();
        }

        if (dataSet.Value is not { } found)
        {
            return GenericResult<IReadOnlyList<QualityCheckTarget>>.Failure(QualityCheckLog.DataSetNotFound(_logger, dataSetId));
        }

        var attached = await _links.EvaluationsOf(DataSetKind, dataSetId, cancellationToken).ConfigureAwait(false);
        if (attached.IsFailure || attached.Value is not { } evaluations)
        {
            return attached.ToNewResult<IReadOnlyList<QualityCheckTarget>>();
        }

        return Read([.. evaluations.Select(Own).OfType<(IQualityEvaluationConfiguration Configuration, IQualityEvaluationType Type)>()
            .Select(own => new QualityCheckTarget(own.Configuration, own.Type, found.Id, found.Name))]);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<QualityCheckTarget>>> OfEvaluation(Guid evaluationId, CancellationToken cancellationToken = default)
    {
        var stored = await _evaluations.Get(evaluationId, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.ToNewResult<IReadOnlyList<QualityCheckTarget>>();
        }

        if (stored.Value is not { } evaluation)
        {
            return GenericResult<IReadOnlyList<QualityCheckTarget>>.Failure(QualityCheckLog.EvaluationNotFound(_logger, evaluationId));
        }

        if (Own(evaluation) is not { } own)
        {
            return GenericResult<IReadOnlyList<QualityCheckTarget>>.Failure(QualityCheckLog.TypeNotRun(_logger, evaluation.Name, evaluation.Implementation));
        }

        var targets = await Targets([own], cancellationToken).ConfigureAwait(false);
        return targets.IsSuccess && targets.Value is { Count: 0 }
            ? GenericResult<IReadOnlyList<QualityCheckTarget>>.Failure(QualityCheckLog.OnNoDataSet(_logger, evaluation.Name))
            : targets;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<QualityCheckTarget>>> Every(CancellationToken cancellationToken = default)
    {
        var stored = await _evaluations.ReadEvery([], null, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, cancellationToken).ConfigureAwait(false);
        return stored.IsFailure || stored.Value is not { } every
            ? stored.ToNewResult<IReadOnlyList<QualityCheckTarget>>()
            : await Targets([.. every.Select(Own).OfType<(IQualityEvaluationConfiguration Configuration, IQualityEvaluationType Type)>()], cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<QualityCheck>>> Check(DataSetRead subject, IReadOnlyList<QualityCheckTarget> targets, CancellationToken cancellationToken = default)
    {
        var checks = new List<QualityCheck>();
        foreach (var target in targets)
        {
            var built = await _evaluators.Get(target.Configuration, cancellationToken).ConfigureAwait(false);
            if (built.IsFailure || built.Value is null)
            {
                return built.ToNewResult<IReadOnlyList<QualityCheck>>();
            }

            if (built.Value is not IQualityEvaluator evaluator)
            {
                return GenericResult<IReadOnlyList<QualityCheck>>.Failure(QualityCheckLog.EvaluatorNotQuality(_logger, target.Configuration.Name, built.Value.GetType().Name));
            }

            var judged = EvaluationDefinitions.Rules(target.Type.Name, target.Type.Fields, target.Configuration, _logger);
            if (judged.IsFailure || judged.Value is null)
            {
                return judged.ToNewResult<IReadOnlyList<QualityCheck>>();
            }

            var clock = Stopwatch.StartNew();
            var verdict = evaluator.Check(subject);
            clock.Stop();
            checks.Add(new QualityCheck(
                target,
                verdict,
                clock.ElapsedMilliseconds,
                new Evaluation<DataSetRead>(
                    target.Configuration.Id, target.Configuration.Name, target.Type, target.Configuration.IsEnabled, target.Configuration.FiresOnEntry, judged.Value, evaluator)));
        }

        return GenericResult<IReadOnlyList<QualityCheck>>.Success(checks);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<EvaluationReport>> Fire(DataSetRead subject, IReadOnlyList<QualityCheck> checks, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Evaluation<DataSetRead>> withRules = [.. checks.Select(check => check.Evaluation).Where(evaluation => evaluation.Rules.Count > 0)];
        var report = await _runner.Judge(subject, withRules, cancellationToken).ConfigureAwait(false);
        if (report.IsSuccess && report.Value is { } judged)
        {
            QualityCheckLog.RulesJudged(_logger, subject.Name, withRules.Count, judged.Fired.Count);
        }

        return report;
    }

    // The evaluation as a check: its Quality type and its own configuration; none for an evaluation of another type.
    private static (IQualityEvaluationConfiguration Configuration, IQualityEvaluationType Type)? Own(IEvaluationImplementationConfiguration evaluation) =>
        evaluation is IQualityEvaluationConfiguration configuration && EvaluationTypes.ByName(evaluation.Implementation) is IQualityEvaluationType type
            ? (configuration, type)
            : null;

    // Each evaluation on each data set it is attached to. One on no data set is in none of them.
    private async Task<IGenericResult<IReadOnlyList<QualityCheckTarget>>> Targets(
        IReadOnlyList<(IQualityEvaluationConfiguration Configuration, IQualityEvaluationType Type)> checks, CancellationToken cancellationToken)
    {
        var targets = new List<QualityCheckTarget>();
        var names = new Dictionary<Guid, string>();
        foreach (var check in checks)
        {
            var subjects = await _links.SubjectsOf(DataSetKind, check.Configuration.Id, cancellationToken).ConfigureAwait(false);
            if (subjects.IsFailure || subjects.Value is not { } dataSetIds)
            {
                return subjects.ToNewResult<IReadOnlyList<QualityCheckTarget>>();
            }

            foreach (var dataSetId in dataSetIds)
            {
                if (!names.TryGetValue(dataSetId, out var name))
                {
                    var dataSet = await _dataSets.Get(dataSetId, cancellationToken).ConfigureAwait(false);
                    if (dataSet.IsFailure)
                    {
                        return dataSet.ToNewResult<IReadOnlyList<QualityCheckTarget>>();
                    }

                    if (dataSet.Value is not { } found)
                    {
                        return GenericResult<IReadOnlyList<QualityCheckTarget>>.Failure(
                            QualityCheckLog.DataSetOfEvaluationNotFound(_logger, check.Configuration.Name, dataSetId));
                    }

                    name = found.Name;
                    names.Add(dataSetId, name);
                }

                targets.Add(new QualityCheckTarget(check.Configuration, check.Type, dataSetId, name));
            }
        }

        return Read(targets);
    }

    private IGenericResult<IReadOnlyList<QualityCheckTarget>> Read(List<QualityCheckTarget> targets)
    {
        QualityCheckLog.ChecksRead(_logger, targets.Count);
        return GenericResult<IReadOnlyList<QualityCheckTarget>>.Success(targets);
    }
}
