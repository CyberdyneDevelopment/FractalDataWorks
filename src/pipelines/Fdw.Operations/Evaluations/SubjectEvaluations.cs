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
    private readonly ILogger<SubjectEvaluations<TSubject>> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EvaluationReport>> Judge(TSubject subject, CancellationToken cancellationToken = default)
    {
        var read = await Attached(subject, subject.Kind, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is not { } attached
            ? read.PassUp<EvaluationReport>()
            : await Judge(subject, attached, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<EvaluationMatch>>> Holds(TSubject subject, CancellationToken cancellationToken = default)
    {
        var read = await Attached(subject, subject.Kind, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is not { } attached
            ? read.PassUp<IReadOnlyList<EvaluationMatch>>()
            : await Holds(subject, attached, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The rules of the enabled evaluations whose criteria hold for the subject and whose policy holds at admission. A policy or a measurement that cannot be read stops the
    /// answer: a gate never admits on a rule it could not judge.
    /// </summary>
    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<EvaluationMatch>>> Holds(TSubject subject, IReadOnlyList<Evaluation<TSubject>> evaluations, CancellationToken cancellationToken = default)
    {
        var held = new List<EvaluationMatch>();
        foreach (var evaluation in evaluations.Where(evaluation => evaluation.IsEnabled))
        {
            var measured = await Measure(subject, evaluation, cancellationToken).ConfigureAwait(false);
            if (!measured.HasSucceeded(out var measuredValue) || measuredValue is null)
            {
                return measured.PassUp<IReadOnlyList<EvaluationMatch>>();
            }

            // An evaluation that could not judge the subject holds nothing; Measure logged why.
            if (measuredValue is not { IsJudged: true } measurement)
            {
                continue;
            }

            var matched = await Matched(subject, evaluation, Named(measurement), held, cancellationToken).ConfigureAwait(false);
            if (!matched.IsSuccess)
            {
                return matched.PassUp<IReadOnlyList<EvaluationMatch>>();
            }
        }

        return Result<IReadOnlyList<EvaluationMatch>>.Succeeded(held);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<EvaluationReport>> Judge(TSubject subject, IReadOnlyList<Evaluation<TSubject>> evaluations, CancellationToken cancellationToken = default)
    {
        var enabled = evaluations.Where(evaluation => evaluation.IsEnabled).ToList();
        if (enabled.Count == 0)
        {
            EvaluationLog<SubjectEvaluations<TSubject>>.NoEvaluation(_logger, subject.Kind.Name, subject.Name);
            return Result<EvaluationReport>.Succeeded(new EvaluationReport(0, [], [], []));
        }

        var report = new Judging();
        foreach (var evaluation in enabled)
        {
            var judged = await Judge(subject, evaluation, report, cancellationToken).ConfigureAwait(false);
            if (!judged.IsSuccess)
            {
                return judged.PassUp<EvaluationReport>();
            }
        }

        EvaluationLog<SubjectEvaluations<TSubject>>.Judged(_logger, subject.Kind.Name, subject.Name, enabled.Count, report.Fired.Count, report.NotMeasured.Count);
        return Result<EvaluationReport>.Succeeded(new EvaluationReport(enabled.Count, report.Fired, report.NotMeasured, report.NotJudged));
    }

    // One evaluation: measure, judge each rule, keep the judgment.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Judge(TSubject subject, Evaluation<TSubject> evaluation, Judging report, CancellationToken cancellationToken)
    {
        var measured = await Measure(subject, evaluation, cancellationToken).ConfigureAwait(false);
        if (!measured.HasSucceeded(out var measuredValue) || measuredValue is not { } measurement)
        {
            return measured.PassUp();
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
            if (!ruled.IsSuccess)
            {
                return ruled;
            }
        }

        return report.Fired.Count > firedBefore
            ? await Keep(subject, evaluation, JudgmentOutcomes.ByName("Fired"), null, report.Fired[^1], cancellationToken).ConfigureAwait(false)
            : await Keep(subject, evaluation, JudgmentOutcomes.ByName("NotFired"), null, null, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> JudgeRule(
        TSubject subject, Evaluation<TSubject> evaluation, int number, Dictionary<string, object?> values, string occurrenceKey, Judging report, CancellationToken cancellationToken)
    {
        var rule = evaluation.Rules[number - 1];
        var missing = EvaluationCriteria.FieldsNamed(rule.Criteria).Where(field => !values.ContainsKey(field)).ToList();
        if (missing.Count > 0)
        {
            report.NotMeasured.Add(new EvaluationNotMeasured(evaluation.Name, number, missing));
            EvaluationLog<SubjectEvaluations<TSubject>>.RuleNotMeasured(_logger, evaluation.Name, number, subject.Kind.Name, subject.Name, string.Join(", ", missing));
            return Result.Succeeded();
        }

        var entry = new EvaluationEntryKey(subject.TenantId, evaluation.Id, evaluation.Name, number, subject.Kind.Name, subject.SubjectId, occurrenceKey);
        var met = InMemoryQuery.Matches(values, rule.Criteria, _logger);
        if (!met.HasSucceeded(out var isMet))
        {
            return met.PassUp();
        }

        if (!isMet)
        {
            return evaluation.FiresOnEntry ? await _entries.Leave(entry, subject.At, cancellationToken).ConfigureAwait(false) : Result.Succeeded();
        }

        if (evaluation.FiresOnEntry)
        {
            var entered = await _entries.Enter(entry, subject.At, cancellationToken).ConfigureAwait(false);
            if (!entered.HasSucceeded(out var enteredValue))
            {
                return entered.PassUp();
            }

            // It had entered already, so there is nothing to fire.
            if (!enteredValue)
            {
                return Result.Succeeded();
            }
        }

        report.Fired.Add(await Fire(subject, evaluation, number, rule, values, cancellationToken).ConfigureAwait(false));
        return Result.Succeeded();
    }

    private async Task<EvaluationFired> Fire(
        TSubject subject, Evaluation<TSubject> evaluation, int number, EvaluationRule rule, Dictionary<string, object?> values, CancellationToken cancellationToken)
    {
        var reason = Reason(subject, evaluation.Name, number, rule, values);
        var read = await _policies.Get(rule.PolicyId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } policy)
        {
            EvaluationLog<SubjectEvaluations<TSubject>>.ConsequenceFailed(_logger, rule.PolicyId, number, evaluation.Name, read.CurrentMessage);
            return new EvaluationFired(evaluation.Name, number, rule.PolicyId, string.Empty, string.Empty, reason, read.PassUp());
        }

        EvaluationLog<SubjectEvaluations<TSubject>>.RuleMatched(_logger, evaluation.Name, number, policy.Type.Name, policy.Name, reason);

        // A policy that holds at admission (HoldNewRuns) acts where a run is admitted, through Holds; here its rule is only reported as fired.
        var result = policy.Type.ActsAt.ActsWhenFired
            ? await _policies.Act(policy.Id, new PolicyFiring<IEvaluationSubject>(subject, evaluation.Name, number, values, reason), cancellationToken).ConfigureAwait(false)
            : Result.Succeeded();
        if (result.IsFailure)
        {
            EvaluationLog<SubjectEvaluations<TSubject>>.ConsequenceFailed(_logger, policy.Id, number, evaluation.Name, result.CurrentMessage);
        }

        return new EvaluationFired(evaluation.Name, number, policy.Id, policy.Name, policy.Type.Name, reason, result);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Matched(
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
            if (!met.HasSucceeded(out var isMet))
            {
                return met.PassUp();
            }

            if (!isMet)
            {
                continue;
            }

            var policy = await _policies.Get(rule.PolicyId, cancellationToken).ConfigureAwait(false);
            if (!policy.HasSucceeded(out var policyValue) || policyValue is null)
            {
                return policy.PassUp();
            }

            if (policyValue.Type.ActsAt.HoldsAtAdmission)
            {
                held.Add(new EvaluationMatch(evaluation.Name, number, rule.PolicyId, Reason(subject, evaluation.Name, number, rule, values)));
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Measurement>> Measure(TSubject subject, Evaluation<TSubject> evaluation, CancellationToken cancellationToken)
    {
        var measured = await evaluation.Evaluator.Measure(subject, cancellationToken).ConfigureAwait(false);
        if (measured.HasSucceeded(out var measuredValue) && measuredValue is { NotJudged: { } reason } measurement)
        {
            EvaluationLog<SubjectEvaluations<TSubject>>.EvaluationNotJudged(_logger, evaluation.Name, subject.Kind.Name, subject.Name, reason.Name, measurement.Detail);
        }

        return measured;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> Keep(
        TSubject subject, Evaluation<TSubject> evaluation, IJudgmentOutcome outcome, INotJudgedReason? notJudged, EvaluationFired? fired, CancellationToken cancellationToken)
        => _judgments.Keep(
            new EvaluationJudgment(
                subject.TenantId, evaluation.Id, subject.Kind.Name, subject.SubjectId, subject.At, outcome, notJudged, fired is null ? null : (fired.PolicyId, fired.PolicyName)),
            cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<Evaluation<TSubject>>>> Attached(
        TSubject subject, IEvaluationSubjectKind attachedAt, Guid attachedTo, CancellationToken cancellationToken = default)
    {
        var stored = await _attached.Read(attachedAt, attachedTo, cancellationToken).ConfigureAwait(false);
        if (stored.IsCancelled)
        {
            return stored.PassUp<IReadOnlyList<Evaluation<TSubject>>>();
        }

        if (!stored.HasSucceeded(out var storedValue) || storedValue is null)
        {
            return stored.Caused(EvaluationLog<SubjectEvaluations<TSubject>>.EvaluationsNotRead(_logger, attachedAt.Name, subject.Name, stored.CurrentMessage)).PassUp<IReadOnlyList<Evaluation<TSubject>>>();
        }

        var attached = new List<Evaluation<TSubject>>();
        foreach (var configuration in storedValue.Where(configuration => configuration.IsEnabled))
        {
            var built = await Build(subject, configuration, attached, cancellationToken).ConfigureAwait(false);
            if (!built.IsSuccess)
            {
                return built.PassUp<IReadOnlyList<Evaluation<TSubject>>>();
            }
        }

        EvaluationLog<SubjectEvaluations<TSubject>>.EvaluationsLoaded(_logger, attachedAt.Name, subject.Name, attached.Count);
        return Result<IReadOnlyList<Evaluation<TSubject>>>.Succeeded(attached);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyCollection<Guid>>> AttachedAmong(
        IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default)
    {
        var read = await _attached.Among(attachedAt, subjectIds, cancellationToken).ConfigureAwait(false);
        return read.IsFailure
            ? read.Caused(EvaluationLog<SubjectEvaluations<TSubject>>.EvaluationsNotRead(_logger, attachedAt.Name, $"{subjectIds.Count} subjects", read.CurrentMessage)).PassUp<IReadOnlyCollection<Guid>>()
            : read;
    }

    // Builds one stored evaluation's evaluator, or leaves it out when its type judges another subject.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Build(TSubject subject, IEvaluationImplementationConfiguration configuration, List<Evaluation<TSubject>> attached, CancellationToken cancellationToken)
    {
        var type = EvaluationTypes.ByName(configuration.Implementation);
        if (ReferenceEquals(type, EvaluationTypes.NotFound))
        {
            return EvaluationRuleFailures.TypeUnknown(configuration.Name, configuration.Implementation, _logger);
        }

        if (!type.JudgesSubject(subject.SubjectType))
        {
            EvaluationLog<SubjectEvaluations<TSubject>>.EvaluationOfAnotherSubject(_logger, configuration.Name, type.Name, subject.SubjectType.Name, subject.Kind.Name, subject.Name);
            return Result.Succeeded();
        }

        var rules = EvaluationDefinitions.Rules(type.Name, type.Fields, configuration, _logger);
        if (!rules.HasSucceeded(out var rulesValue) || rulesValue is null)
        {
            return rules.PassUp();
        }

        var built = await _evaluators.Get(configuration, cancellationToken).ConfigureAwait(false);
        if (!built.HasSucceeded(out var builtValue))
        {
            return built.PassUp();
        }

        if (builtValue is not IEvaluator<TSubject> evaluator)
        {
            return Failure.From(EvaluationLog<SubjectEvaluations<TSubject>>.EvaluatorNotOfSubject(_logger, type.Name, subject.SubjectType.Name, configuration.Name));
        }

        attached.Add(new Evaluation<TSubject>(configuration.Id, configuration.Name, type, configuration.IsEnabled, configuration.FiresOnEntry, rulesValue, evaluator));
        return Result.Succeeded();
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
