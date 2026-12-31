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
    private readonly ILogger<QualityChecks> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<QualityCheckTarget>>> OnDataSet(Guid dataSetId, CancellationToken cancellationToken = default)
    {
        var dataSet = await _dataSets.Get(dataSetId, cancellationToken).ConfigureAwait(false);
        if (!dataSet.HasSucceeded(out var dataSetValue))
        {
            return dataSet.PassUp<IReadOnlyList<QualityCheckTarget>>();
        }

        if (dataSetValue is not { } found)
        {
            return Failure.From(QualityCheckLog<QualityChecks>.DataSetNotFound(_logger, dataSetId));
        }

        var attached = await _links.EvaluationsOf(DataSetKind, dataSetId, cancellationToken).ConfigureAwait(false);
        if (!attached.HasSucceeded(out var attachedValue) || attachedValue is not { } evaluations)
        {
            return attached.PassUp<IReadOnlyList<QualityCheckTarget>>();
        }

        return Read([.. evaluations.Select(Own).OfType<(IQualityEvaluationConfiguration Configuration, IQualityEvaluationType Type)>()
            .Select(own => new QualityCheckTarget(own.Configuration, own.Type, found.Id, found.Name))]);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<QualityCheckTarget>>> OfEvaluation(Guid evaluationId, CancellationToken cancellationToken = default)
    {
        var stored = await _evaluations.Get(evaluationId, cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue))
        {
            return stored.PassUp<IReadOnlyList<QualityCheckTarget>>();
        }

        if (storedValue is not { } evaluation)
        {
            return Failure.From(QualityCheckLog<QualityChecks>.EvaluationNotFound(_logger, evaluationId));
        }

        if (Own(evaluation) is not { } own)
        {
            return Failure.From(QualityCheckLog<QualityChecks>.TypeNotRun(_logger, evaluation.Name, evaluation.Implementation));
        }

        var targets = await Targets([own], cancellationToken).ConfigureAwait(false);
        return targets.HasSucceeded(out var targetsValue) && targetsValue is { Count: 0 }
            ? Failure.From(QualityCheckLog<QualityChecks>.OnNoDataSet(_logger, evaluation.Name))
            : targets;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<QualityCheckTarget>>> Every(CancellationToken cancellationToken = default)
    {
        var stored = await _evaluations.ReadEvery([], null, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, cancellationToken).ConfigureAwait(false);
        return !stored.HasSucceeded(out var storedValue) || storedValue is not { } every
            ? stored.PassUp<IReadOnlyList<QualityCheckTarget>>()
            : await Targets([.. every.Select(Own).OfType<(IQualityEvaluationConfiguration Configuration, IQualityEvaluationType Type)>()], cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<QualityCheck>>> Check(DataSetRead subject, IReadOnlyList<QualityCheckTarget> targets, CancellationToken cancellationToken = default)
    {
        var checks = new List<QualityCheck>();
        foreach (var target in targets)
        {
            var built = await _evaluators.Get(target.Configuration, cancellationToken).ConfigureAwait(false);
            if (!built.HasSucceeded(out var builtValue) || builtValue is null)
            {
                return built.PassUp<IReadOnlyList<QualityCheck>>();
            }

            if (builtValue is not IQualityEvaluator evaluator)
            {
                return Failure.From(QualityCheckLog<QualityChecks>.EvaluatorNotQuality(_logger, target.Configuration.Name, builtValue.GetType().Name));
            }

            var judged = EvaluationDefinitions.Rules(target.Type.Name, target.Type.Fields, target.Configuration, _logger);
            if (!judged.HasSucceeded(out var judgedValue) || judgedValue is null)
            {
                return judged.PassUp<IReadOnlyList<QualityCheck>>();
            }

            var clock = Stopwatch.StartNew();
            var verdict = evaluator.Check(subject);
            clock.Stop();
            checks.Add(new QualityCheck(
                target,
                verdict,
                clock.ElapsedMilliseconds,
                new Evaluation<DataSetRead>(
                    target.Configuration.Id, target.Configuration.Name, target.Type, target.Configuration.IsEnabled, target.Configuration.FiresOnEntry, judgedValue, evaluator)));
        }

        return Result<IReadOnlyList<QualityCheck>>.Succeeded(checks);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EvaluationReport>> Fire(DataSetRead subject, IReadOnlyList<QualityCheck> checks, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Evaluation<DataSetRead>> withRules = [.. checks.Select(check => check.Evaluation).Where(evaluation => evaluation.Rules.Count > 0)];
        var report = await _runner.Judge(subject, withRules, cancellationToken).ConfigureAwait(false);
        if (report.HasSucceeded(out var reportValue) && reportValue is { } judged)
        {
            QualityCheckLog<QualityChecks>.RulesJudged(_logger, subject.Name, withRules.Count, judged.Fired.Count);
        }

        return report;
    }

    // The evaluation as a check: its Quality type and its own configuration; none for an evaluation of another type.
    private static (IQualityEvaluationConfiguration Configuration, IQualityEvaluationType Type)? Own(IEvaluationImplementationConfiguration evaluation) =>
        evaluation is IQualityEvaluationConfiguration configuration && EvaluationTypes.ByName(evaluation.Implementation) is IQualityEvaluationType type
            ? (configuration, type)
            : null;

    // Each evaluation on each data set it is attached to. One on no data set is in none of them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<QualityCheckTarget>>> Targets(
        IReadOnlyList<(IQualityEvaluationConfiguration Configuration, IQualityEvaluationType Type)> checks, CancellationToken cancellationToken)
    {
        var targets = new List<QualityCheckTarget>();
        var names = new Dictionary<Guid, string>();
        foreach (var check in checks)
        {
            var subjects = await _links.SubjectsOf(DataSetKind, check.Configuration.Id, cancellationToken).ConfigureAwait(false);
            if (!subjects.HasSucceeded(out var subjectsValue) || subjectsValue is not { } dataSetIds)
            {
                return subjects.PassUp<IReadOnlyList<QualityCheckTarget>>();
            }

            foreach (var dataSetId in dataSetIds)
            {
                if (!names.TryGetValue(dataSetId, out var name))
                {
                    var dataSet = await _dataSets.Get(dataSetId, cancellationToken).ConfigureAwait(false);
                    if (!dataSet.HasSucceeded(out var dataSetValue))
                    {
                        return dataSet.PassUp<IReadOnlyList<QualityCheckTarget>>();
                    }

                    if (dataSetValue is not { } found)
                    {
                        return Failure.From(
                            QualityCheckLog<QualityChecks>.DataSetOfEvaluationNotFound(_logger, check.Configuration.Name, dataSetId));
                    }

                    name = found.Name;
                    names.Add(dataSetId, name);
                }

                targets.Add(new QualityCheckTarget(check.Configuration, check.Type, dataSetId, name));
            }
        }

        return Read(targets);
    }

    [ReturnsResultCodes]
    private Result<IReadOnlyList<QualityCheckTarget>> Read(List<QualityCheckTarget> targets)
    {
        QualityCheckLog<QualityChecks>.ChecksRead(_logger, targets.Count);
        return Result<IReadOnlyList<QualityCheckTarget>>.Succeeded(targets);
    }
}
