using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// Judges a subject against the evaluations attached to it (FDW-9499), the one call a subject's code makes. Of the evaluations attached where the subject is, those whose type
/// judges this subject are taken (a pipeline also holds evaluations of its runs' queue, and those are left out of a judgment of a run). For each enabled one: its evaluator
/// measures the subject, each rule is matched against what was measured, the policy of a rule that matches acts, and the judgment is kept in ops.EvaluationJudgment.
/// </summary>
/// <remarks>
/// Nothing is assumed. An evaluation whose evaluator could not judge the subject is reported as not judged and never fires. A rule that reads a field
/// that was not measured is reported as not measured, so a missing figure never reads as zero. A rule that fires on entry fires only when this call opens its entry in
/// ops.EvaluationEntry, so it fires once per entry on every host. A store that cannot be read or written stops the call with its failure.
/// </remarks>
/// <typeparam name="TSubject">The subject judged.</typeparam>
internal sealed class SubjectEvaluations<TSubject> : IEvaluations<TSubject>
    where TSubject : IEvaluationSubject
{
    private readonly AttachedEvaluations _attached;
    private readonly IEvaluationServiceProvider _evaluators;
    private readonly IPolicies _policies;
    private readonly IEvaluationEntries _entries;
    private readonly IEvaluationJudgments _judgments;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="SubjectEvaluations{TSubject}"/> class.</summary>
    /// <param name="attached">Reads the evaluations attached to a subject.</param>
    /// <param name="evaluators">Builds each evaluation's evaluator through its type's factory.</param>
    /// <param name="policies">Has the policy a matching rule refers to act.</param>
    /// <param name="entries">The entries of rules that fire on entry.</param>
    /// <param name="judgments">The last judgment of each evaluation on each subject.</param>
    /// <param name="logger">The logger.</param>
    public SubjectEvaluations(
        AttachedEvaluations attached, IEvaluationServiceProvider evaluators, IPolicies policies, IEvaluationEntries entries, IEvaluationJudgments judgments,
        ILogger<SubjectEvaluations<TSubject>>? logger = null)
    {
        _attached = attached;
        _evaluators = evaluators;
        _policies = policies;
        _entries = entries;
        _judgments = judgments;
        _logger = logger ?? NullLogger<SubjectEvaluations<TSubject>>.Instance;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<EvaluationReport>> Judge(TSubject subject, CancellationToken cancellationToken = default)
    {
        var read = await Attached(subject, subject.Kind, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is not { } attached
            ? read.ToNewResult<EvaluationReport>()
            : await Judge(subject, attached, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(TSubject subject, CancellationToken cancellationToken = default)
    {
        var read = await Attached(subject, subject.Kind, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is not { } attached
            ? read.ToNewResult<IReadOnlyList<EvaluationMatch>>()
            : await Holds(subject, attached, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The rules of the enabled evaluations whose criteria hold for the subject and whose policy holds at admission. A policy or a measurement that cannot be read stops the
    /// answer: a gate never admits on a rule it could not judge.
    /// </summary>
    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(TSubject subject, IReadOnlyList<Evaluation<TSubject>> evaluations, CancellationToken cancellationToken = default)
    {
        var held = new List<EvaluationMatch>();
        foreach (var evaluation in evaluations.Where(evaluation => evaluation.IsEnabled))
        {
            var measured = await Measure(subject, evaluation, cancellationToken).ConfigureAwait(false);
            if (measured.IsFailure || measured.Value is null)
            {
                return measured.ToNewResult<IReadOnlyList<EvaluationMatch>>();
            }

            // An evaluation that could not judge the subject holds nothing; Measure logged why.
            if (measured.Value is not { IsJudged: true } measurement)
            {
                continue;
            }

            var matched = await Matched(subject, evaluation, Named(measurement), held, cancellationToken).ConfigureAwait(false);
            if (matched.IsFailure)
            {
                return matched.ToNewResult<IReadOnlyList<EvaluationMatch>>();
            }
        }

        return GenericResult<IReadOnlyList<EvaluationMatch>>.Success(held);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<EvaluationReport>> Judge(TSubject subject, IReadOnlyList<Evaluation<TSubject>> evaluations, CancellationToken cancellationToken = default)
    {
        var enabled = evaluations.Where(evaluation => evaluation.IsEnabled).ToList();
        if (enabled.Count == 0)
        {
            EvaluationLog.NoEvaluation(_logger, subject.Kind.Name, subject.Name);
            return GenericResult<EvaluationReport>.Success(new EvaluationReport(0, [], [], []));
        }

        var report = new Judging();
        foreach (var evaluation in enabled)
        {
            var judged = await Judge(subject, evaluation, report, cancellationToken).ConfigureAwait(false);
            if (judged.IsFailure)
            {
                return judged.ToNewResult<EvaluationReport>();
            }
        }

        EvaluationLog.Judged(_logger, subject.Kind.Name, subject.Name, enabled.Count, report.Fired.Count, report.NotMeasured.Count);
        return GenericResult<EvaluationReport>.Success(new EvaluationReport(enabled.Count, report.Fired, report.NotMeasured, report.NotJudged));
    }

    // One evaluation: measure, judge each rule, keep the judgment.
    private async Task<IGenericResult> Judge(TSubject subject, Evaluation<TSubject> evaluation, Judging report, CancellationToken cancellationToken)
    {
        var measured = await Measure(subject, evaluation, cancellationToken).ConfigureAwait(false);
        if (measured.IsFailure || measured.Value is not { } measurement)
        {
            return measured;
        }

        if (measurement.NotJudged is { } reason)
        {
            report.NotJudged.Add(new EvaluationUnjudged(evaluation.Name, reason, measurement.Detail));
            return await Keep(subject, evaluation, JudgmentOutcomes.ByName("NotJudged"), reason, null, cancellationToken).ConfigureAwait(false);
        }

        var firedBefore = report.Fired.Count;
        var values = Named(measurement);
        for (var number = 1; number <= evaluation.Rules.Count; number++)
        {
            var ruled = await JudgeRule(subject, evaluation, number, values, measurement.OccurrenceKey, report, cancellationToken).ConfigureAwait(false);
            if (ruled.IsFailure)
            {
                return ruled;
            }
        }

        return report.Fired.Count > firedBefore
            ? await Keep(subject, evaluation, JudgmentOutcomes.ByName("Fired"), null, report.Fired[^1], cancellationToken).ConfigureAwait(false)
            : await Keep(subject, evaluation, JudgmentOutcomes.ByName("NotFired"), null, null, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult> JudgeRule(
        TSubject subject, Evaluation<TSubject> evaluation, int number, Dictionary<string, object?> values, string occurrenceKey, Judging report, CancellationToken cancellationToken)
    {
        var rule = evaluation.Rules[number - 1];
        var missing = EvaluationCriteria.FieldsNamed(rule.Criteria).Where(field => !values.ContainsKey(field)).ToList();
        if (missing.Count > 0)
        {
            report.NotMeasured.Add(new EvaluationNotMeasured(evaluation.Name, number, missing));
            EvaluationLog.RuleNotMeasured(_logger, evaluation.Name, number, subject.Kind.Name, subject.Name, string.Join(", ", missing));
            return GenericResult.Success();
        }

        var entry = new EvaluationEntryKey(subject.TenantId, evaluation.Id, evaluation.Name, number, subject.Kind.Name, subject.SubjectId, occurrenceKey);
        var met = InMemoryQuery.Matches(values, rule.Criteria, _logger);
        if (met.IsFailure)
        {
            return met;
        }

        if (!met.Value)
        {
            return evaluation.FiresOnEntry ? await _entries.Leave(entry, subject.At, cancellationToken).ConfigureAwait(false) : GenericResult.Success();
        }

        if (evaluation.FiresOnEntry)
        {
            var entered = await _entries.Enter(entry, subject.At, cancellationToken).ConfigureAwait(false);
            if (entered.IsFailure || !entered.Value)
            {
                return entered;
            }
        }

        report.Fired.Add(await Fire(subject, evaluation, number, rule, values, cancellationToken).ConfigureAwait(false));
        return GenericResult.Success();
    }

    private async Task<EvaluationFired> Fire(
        TSubject subject, Evaluation<TSubject> evaluation, int number, EvaluationRule rule, Dictionary<string, object?> values, CancellationToken cancellationToken)
    {
        var reason = Reason(subject, evaluation.Name, number, rule, values);
        var read = await _policies.Get(rule.PolicyId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } policy)
        {
            EvaluationLog.ConsequenceFailed(_logger, rule.PolicyId, number, evaluation.Name, read.CurrentMessage);
            return new EvaluationFired(evaluation.Name, number, rule.PolicyId, string.Empty, string.Empty, reason, read);
        }

        EvaluationLog.RuleMatched(_logger, evaluation.Name, number, policy.Type.Name, policy.Name, reason);

        // A policy that holds at admission (HoldNewRuns) acts where a run is admitted, through Holds; here its rule is only reported as fired.
        var result = policy.Type.ActsAt.ActsWhenFired
            ? await _policies.Act(policy.Id, new PolicyFiring<IEvaluationSubject>(subject, evaluation.Name, number, values, reason), cancellationToken).ConfigureAwait(false)
            : GenericResult.Success();
        if (result.IsFailure)
        {
            EvaluationLog.ConsequenceFailed(_logger, policy.Id, number, evaluation.Name, result.CurrentMessage);
        }

        return new EvaluationFired(evaluation.Name, number, policy.Id, policy.Name, policy.Type.Name, reason, result);
    }

    private async Task<IGenericResult> Matched(
        TSubject subject, Evaluation<TSubject> evaluation, Dictionary<string, object?> values, List<EvaluationMatch> held, CancellationToken cancellationToken)
    {
        for (var number = 1; number <= evaluation.Rules.Count; number++)
        {
            var rule = evaluation.Rules[number - 1];
            if (!EvaluationCriteria.FieldsNamed(rule.Criteria).All(values.ContainsKey))
            {
                continue;
            }

            var met = InMemoryQuery.Matches(values, rule.Criteria, _logger);
            if (met.IsFailure)
            {
                return met;
            }

            if (!met.Value)
            {
                continue;
            }

            var policy = await _policies.Get(rule.PolicyId, cancellationToken).ConfigureAwait(false);
            if (policy.IsFailure || policy.Value is null)
            {
                return policy;
            }

            if (policy.Value.Type.ActsAt.HoldsAtAdmission)
            {
                held.Add(new EvaluationMatch(evaluation.Name, number, rule.PolicyId, Reason(subject, evaluation.Name, number, rule, values)));
            }
        }

        return GenericResult.Success();
    }

    private async Task<IGenericResult<Measurement>> Measure(TSubject subject, Evaluation<TSubject> evaluation, CancellationToken cancellationToken)
    {
        var measured = await evaluation.Evaluator.Measure(subject, cancellationToken).ConfigureAwait(false);
        if (measured.IsSuccess && measured.Value is { NotJudged: { } reason } measurement)
        {
            EvaluationLog.EvaluationNotJudged(_logger, evaluation.Name, subject.Kind.Name, subject.Name, reason.Name, measurement.Detail);
        }

        return measured;
    }

    private Task<IGenericResult> Keep(
        TSubject subject, Evaluation<TSubject> evaluation, IJudgmentOutcome outcome, INotJudgedReason? notJudged, EvaluationFired? fired, CancellationToken cancellationToken)
        => _judgments.Keep(
            new EvaluationJudgment(
                subject.TenantId, evaluation.Id, subject.Kind.Name, subject.SubjectId, subject.At, outcome, notJudged, fired is null ? null : (fired.PolicyId, fired.PolicyName)),
            cancellationToken);

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<Evaluation<TSubject>>>> Attached(
        TSubject subject, IEvaluationSubjectKind attachedAt, Guid attachedTo, CancellationToken cancellationToken = default)
    {
        var stored = await _attached.Read(attachedAt, attachedTo, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure || stored.Value is null)
        {
            return GenericResult<IReadOnlyList<Evaluation<TSubject>>>.Failure(EvaluationLog.EvaluationsNotRead(_logger, attachedAt.Name, subject.Name, stored.CurrentMessage));
        }

        var attached = new List<Evaluation<TSubject>>();
        foreach (var configuration in stored.Value.Where(configuration => configuration.IsEnabled))
        {
            var built = await Build(subject, configuration, attached, cancellationToken).ConfigureAwait(false);
            if (built.IsFailure)
            {
                return built.ToNewResult<IReadOnlyList<Evaluation<TSubject>>>();
            }
        }

        EvaluationLog.EvaluationsLoaded(_logger, attachedAt.Name, subject.Name, attached.Count);
        return GenericResult<IReadOnlyList<Evaluation<TSubject>>>.Success(attached);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyCollection<Guid>>> AttachedAmong(
        IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
    {
        var read = await _attached.Among(attachedAt, subjectIds, cancellationToken).ConfigureAwait(false);
        return read.IsFailure
            ? GenericResult<IReadOnlyCollection<Guid>>.Failure(EvaluationLog.EvaluationsNotRead(_logger, attachedAt.Name, $"{subjectIds.Count} subjects", read.CurrentMessage))
            : read;
    }

    // Builds one stored evaluation's evaluator, or leaves it out when its type judges another subject.
    private async Task<IGenericResult> Build(TSubject subject, IEvaluationImplementationConfiguration configuration, List<Evaluation<TSubject>> attached, CancellationToken cancellationToken)
    {
        var type = EvaluationTypes.ByName(configuration.Implementation);
        if (ReferenceEquals(type, EvaluationTypes.NotFound))
        {
            return EvaluationRuleFailures.TypeUnknown(configuration.Name, configuration.Implementation, _logger);
        }

        if (!type.JudgesSubject(subject.SubjectType))
        {
            EvaluationLog.EvaluationOfAnotherSubject(_logger, configuration.Name, type.Name, subject.SubjectType.Name, subject.Kind.Name, subject.Name);
            return GenericResult.Success();
        }

        var rules = EvaluationDefinitions.Rules(type.Name, type.Fields, configuration, _logger);
        if (rules.IsFailure || rules.Value is null)
        {
            return rules;
        }

        var built = await _evaluators.Get(configuration, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built;
        }

        if (built.Value is not IEvaluator<TSubject> evaluator)
        {
            return GenericResult.Failure(EvaluationLog.EvaluatorNotOfSubject(_logger, type.Name, subject.SubjectType.Name, configuration.Name));
        }

        attached.Add(new Evaluation<TSubject>(configuration.Id, configuration.Name, type, configuration.IsEnabled, configuration.FiresOnEntry, rules.Value, evaluator));
        return GenericResult.Success();
    }

    private static Dictionary<string, object?> Named(Measurement measurement) => new(measurement.Values, StringComparer.OrdinalIgnoreCase);

    private static string Reason(TSubject subject, string evaluation, int number, EvaluationRule rule, Dictionary<string, object?> values) =>
        $"Rule {number} of evaluation '{evaluation}' matched on {subject.Kind.Name} '{subject.Name}': "
        + string.Join(", ", EvaluationCriteria.FieldsNamed(rule.Criteria).Select(field => $"{field} = {values[field]}"));

    // What one judgment of a subject has come to so far.
    private sealed class Judging
    {
        public List<EvaluationUnjudged> NotJudged { get; } = [];

        public List<EvaluationFired> Fired { get; } = [];

        public List<EvaluationNotMeasured> NotMeasured { get; } = [];
    }
}
