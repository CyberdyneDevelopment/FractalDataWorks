using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The one evaluator of evaluations (FDW-3936): loads the evaluations attached to a subject, or takes a set the caller holds, judges each rule of each enabled evaluation against
/// the reported values with the predicate logic the data layer already has, and fires the consequence of every rule that matches.
/// </summary>
/// <remarks>
/// Nothing is assumed. A subject with no evaluation is not judged. A rule that names a value the subject did not report is not judged and is reported as not measured, so a
/// missing figure never reads as zero. A consequence that fails does not stop the rules after it; its failure is in the report and in the log. An evaluation that fires on entry
/// fires when its criteria start to hold and not again until they have stopped holding.
/// </remarks>
public sealed class Evaluator : IEvaluator
{
    private readonly IEvaluationSource _source;
    private readonly IServiceProvider _services;
    private readonly EvaluationEntryTracker _entries;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="Evaluator"/> class.</summary>
    /// <param name="source">Finds the evaluations attached to a subject.</param>
    /// <param name="services">The host services the consequences act through.</param>
    /// <param name="entries">Remembers which rules are holding, for evaluations that fire on entry.</param>
    /// <param name="logger">The logger.</param>
    public Evaluator(IEvaluationSource source, IServiceProvider services, EvaluationEntryTracker entries, ILogger<Evaluator>? logger = null)
    {
        _source = source;
        _services = services;
        _entries = entries;
        _logger = logger ?? NullLogger<Evaluator>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<EvaluationReport>> Report(EvaluationSubject subject, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default)
    {
        var attached = await _source.For(subject, cancellationToken).ConfigureAwait(false);
        if (attached.IsFailure || attached.Value is null)
        {
            return GenericResult<EvaluationReport>.Failure(EvaluationLog.EvaluationsNotRead(_logger, subject.Kind, subject.Name, attached.CurrentMessage));
        }

        return await Judge(subject, attached.Value, values, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<EvaluationReport>> Judge(
        EvaluationSubject subject, IReadOnlyList<IEvaluationDefinition> evaluations, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default)
    {
        var enabled = evaluations.Where(evaluation => evaluation.IsEnabled).ToList();
        if (enabled.Count == 0)
        {
            EvaluationLog.NoEvaluation(_logger, subject.Kind, subject.Name);
            return GenericResult<EvaluationReport>.Success(new EvaluationReport(0, [], []));
        }

        var named = new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase);
        var fired = new List<EvaluationFired>();
        var notMeasured = new List<EvaluationNotMeasured>();
        foreach (var evaluation in enabled)
        {
            for (var index = 0; index < evaluation.Rules.Count; index++)
            {
                await Judge(subject, evaluation, index + 1, named, fired, notMeasured, cancellationToken).ConfigureAwait(false);
            }
        }

        EvaluationLog.Judged(_logger, subject.Kind, subject.Name, enabled.Count, fired.Count, notMeasured.Count);
        return GenericResult<EvaluationReport>.Success(new EvaluationReport(enabled.Count, fired, notMeasured));
    }

    /// <inheritdoc />
    public IReadOnlyList<EvaluationMatch> Holds(
        EvaluationSubject subject, IReadOnlyList<IEvaluationDefinition> evaluations, IReadOnlyDictionary<string, object?> values, string escalation)
    {
        var named = new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase);
        var held = new List<EvaluationMatch>();
        foreach (var evaluation in evaluations.Where(evaluation => evaluation.IsEnabled))
        {
            for (var index = 0; index < evaluation.Rules.Count; index++)
            {
                var rule = evaluation.Rules[index];
                if (string.Equals(rule.Escalation, escalation, StringComparison.Ordinal) && Matches(rule, named))
                {
                    held.Add(new EvaluationMatch(evaluation.Name, index + 1, rule.Escalation, Reason(subject, evaluation.Name, index + 1, rule, named)));
                }
            }
        }

        return held;
    }

    private static bool Matches(EvaluationRule rule, Dictionary<string, object?> values) =>
        EvaluationCriteria.FieldsNamed(rule.Criteria).All(values.ContainsKey) && InMemoryQuery.Matches(values, rule.Criteria);

    private static string Reason(EvaluationSubject subject, string evaluation, int number, EvaluationRule rule, Dictionary<string, object?> values) =>
        $"Rule {number} of evaluation '{evaluation}' matched on {subject.Kind} '{subject.Name}': "
        + string.Join(", ", EvaluationCriteria.FieldsNamed(rule.Criteria).Select(field => $"{field} = {values[field]}"));

    private async Task Judge(
        EvaluationSubject subject, IEvaluationDefinition evaluation, int number, Dictionary<string, object?> values,
        List<EvaluationFired> fired, List<EvaluationNotMeasured> notMeasured, CancellationToken cancellationToken)
    {
        var rule = evaluation.Rules[number - 1];
        var missing = EvaluationCriteria.FieldsNamed(rule.Criteria).Where(field => !values.ContainsKey(field)).ToList();
        if (missing.Count > 0)
        {
            notMeasured.Add(new EvaluationNotMeasured(evaluation.Name, number, missing));
            EvaluationLog.RuleNotMeasured(_logger, evaluation.Name, number, subject.Kind, subject.Name, string.Join(", ", missing));
            return;
        }

        var key = EvaluationEntryTracker.KeyOf(subject.TenantId, subject.Kind, subject.SubjectId, evaluation.Name, number);
        if (!InMemoryQuery.Matches(values, rule.Criteria))
        {
            _entries.Left(key);
            return;
        }

        if (evaluation.FiresOnEntry && !_entries.Entered(key))
        {
            return;
        }

        await Fire(subject, evaluation, number, rule, values, fired, cancellationToken).ConfigureAwait(false);
    }

    private async Task Fire(
        EvaluationSubject subject, IEvaluationDefinition evaluation, int number, EvaluationRule rule, Dictionary<string, object?> values,
        List<EvaluationFired> fired, CancellationToken cancellationToken)
    {
        var reason = Reason(subject, evaluation.Name, number, rule, values);
        var escalation = ResultPolicies.ByName(rule.Escalation);
        if (ReferenceEquals(escalation, ResultPolicies.NotFound))
        {
            fired.Add(new EvaluationFired(evaluation.Name, number, rule.Escalation, reason, GenericResult.Failure(EvaluationLog.EscalationUnknown(_logger, evaluation.Name, number, rule.Escalation))));
            return;
        }

        EvaluationLog.RuleMatched(_logger, evaluation.Name, number, rule.Escalation, reason);
        var result = await escalation
            .Handle(new EscalationFiring(subject, evaluation.Name, number, rule, values, reason), _services, _logger, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            EvaluationLog.ConsequenceFailed(_logger, rule.Escalation, number, evaluation.Name, result.CurrentMessage);
        }

        fired.Add(new EvaluationFired(evaluation.Name, number, rule.Escalation, reason, result));
    }
}

/// <summary>The <see cref="IEvaluator{TSubject}"/> of one kind of subject (FDW-7477): it asks the evaluator for a subject of that kind and refuses any other.</summary>
/// <typeparam name="TSubject">The kind of subject, an option of <c>EvaluationSubjectKinds</c>.</typeparam>
public sealed class Evaluator<TSubject> : IEvaluator<TSubject>
    where TSubject : IEvaluationSubjectKind
{
    private readonly IEvaluator _evaluator;
    private readonly ILogger<Evaluator<TSubject>> _logger;

    /// <summary>Initializes a new instance of the <see cref="Evaluator{TSubject}"/> class.</summary>
    /// <param name="evaluator">The evaluator that judges.</param>
    /// <param name="logger">The logger.</param>
    public Evaluator(IEvaluator evaluator, ILogger<Evaluator<TSubject>>? logger = null)
    {
        _evaluator = evaluator;
        _logger = logger ?? NullLogger<Evaluator<TSubject>>.Instance;
    }

    /// <inheritdoc />
    public Task<IGenericResult<EvaluationReport>> Report(EvaluationSubject subject, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default) =>
        EvaluationSubjectKinds.ByName(subject.Kind) is TSubject
            ? _evaluator.Report(subject, values, cancellationToken)
            : Task.FromResult(GenericResult<EvaluationReport>.Failure(EvaluationLog.SubjectKindRefused(_logger, typeof(TSubject).Name, subject.Kind, subject.Name)));
}
