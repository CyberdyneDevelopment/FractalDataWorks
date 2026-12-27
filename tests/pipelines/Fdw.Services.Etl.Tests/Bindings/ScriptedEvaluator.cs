using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Evaluations.ComponentIo;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The evaluations of a component's run as the scenario says they answer (FDW-9496: in place of the evaluator of 1.8.0): each keeps what the ComponentIo evaluator measures
/// of the run it is asked to judge, and answers a rule that fires, an evaluation that could not judge the run, evaluations that cannot be read, or no answer.
/// </summary>
internal sealed class ScriptedEvaluator : IEvaluations<ComponentRun>
{
    public Task<IGenericResult<IReadOnlyCollection<Guid>>> AttachedAmong(
        IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IGenericResult<IReadOnlyCollection<Guid>>>(GenericResult<IReadOnlyCollection<Guid>>.Success(subjectIds));

    private readonly object _gate = new();
    private readonly TaskCompletionSource _never = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Dictionary<string, IReadOnlyDictionary<string, object?>> Reported { get; } = new(StringComparer.Ordinal);

    /// <summary>The subject whose rule fires whenever it reports.</summary>
    public string? Unmet { get; set; }

    /// <summary>The subject whose rule fires when it reports this result code.</summary>
    public (string Subject, string Code)? UnmetOnCode { get; set; }

    /// <summary>The subject an evaluation could not judge, and why.</summary>
    public (string Subject, string Detail)? Unjudged { get; set; }

    public bool Unreadable { get; set; }

    /// <summary>A report is taken and never answered.</summary>
    public bool NeverAnswers { get; set; }

    /// <summary>A report that is never answered ends when its token is cancelled.</summary>
    public bool StopsWhenCancelled { get; set; }

    public Task<IGenericResult<EvaluationReport>> Judge(ComponentRun subject, CancellationToken cancellationToken = default)
    {
        var values = ComponentIoEvaluator.Reported(subject);
        lock (_gate)
        {
            Reported[subject.Name] = values;
        }

        if (NeverAnswers)
        {
            return Unanswered(cancellationToken);
        }

        if (Unreadable)
        {
            return Task.FromResult(GenericResult<EvaluationReport>.Failure(RunEvaluationLog.ReportFailed(NullLogger.Instance, subject.Name, "the evaluations cannot be read")));
        }

        var onCode = UnmetOnCode is { } wanted && string.Equals(wanted.Subject, subject.Name, StringComparison.Ordinal)
            && values.TryGetValue(ComponentIoEvaluator.ResultCode, out var code) && string.Equals(code as string, wanted.Code, StringComparison.Ordinal);
        IReadOnlyList<EvaluationFired> fired = onCode || string.Equals(Unmet, subject.Name, StringComparison.Ordinal)
            ? [new EvaluationFired("watch", 1, Guid.Parse("55555555-5555-4555-8555-555555555555"), "page-the-team", "Alert", "the rule matched", GenericResult.Success())]
            : [];
        IReadOnlyList<EvaluationUnjudged> unjudged = Unjudged is { } notJudged && string.Equals(notJudged.Subject, subject.Name, StringComparison.Ordinal)
            ? [new EvaluationUnjudged("history", NotJudgedReasons.ByName("HistoryTooShort"), notJudged.Detail)]
            : [];
        return Task.FromResult(GenericResult<EvaluationReport>.Success(new EvaluationReport(fired.Count + unjudged.Count, fired, [], unjudged)));
    }

    private async Task<IGenericResult<EvaluationReport>> Unanswered(CancellationToken cancellationToken)
    {
        await (StopsWhenCancelled ? _never.Task.WaitAsync(cancellationToken) : _never.Task).ConfigureAwait(false);
        return GenericResult<EvaluationReport>.Success(new EvaluationReport(0, [], []));
    }

    public Task<IGenericResult<EvaluationReport>> Judge(ComponentRun subject, IReadOnlyList<Evaluation<ComponentRun>> evaluations, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Evaluating a run never judges a held set of evaluations.");

    public Task<IGenericResult<IReadOnlyList<Evaluation<ComponentRun>>>> Attached(
        ComponentRun subject, IEvaluationSubjectKind attachedAt, Guid attachedTo, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Evaluating a run never reads the evaluations attached elsewhere.");

    public Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(ComponentRun subject, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Evaluating a run never asks which rules hold at admission.");

    public Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(
        ComponentRun subject, IReadOnlyList<Evaluation<ComponentRun>> evaluations, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Evaluating a run never asks which rules hold at admission.");
}
