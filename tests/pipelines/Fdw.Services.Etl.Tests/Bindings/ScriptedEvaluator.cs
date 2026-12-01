using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Evaluations;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>An evaluator that keeps what each subject reported and answers as the scenario says: a rule that fires, evaluations that cannot be read, or no answer.</summary>
internal sealed class ScriptedEvaluator : IEvaluator
{
    private readonly object _gate = new();
    private readonly TaskCompletionSource _never = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Dictionary<string, IReadOnlyDictionary<string, object?>> Reported { get; } = new(StringComparer.Ordinal);

    /// <summary>The subject whose rule fires whenever it reports.</summary>
    public string? Unmet { get; set; }

    /// <summary>The subject whose rule fires when it reports this result code.</summary>
    public (string Subject, string Code)? UnmetOnCode { get; set; }

    public bool Unreadable { get; set; }

    /// <summary>A report is taken and never answered.</summary>
    public bool NeverAnswers { get; set; }

    /// <summary>A report that is never answered ends when its token is cancelled.</summary>
    public bool StopsWhenCancelled { get; set; }

    public Task<IGenericResult<EvaluationReport>> Report(EvaluationSubject subject, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default)
    {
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
            && values.TryGetValue(ComponentIoEvaluationType.ResultCode, out var code) && string.Equals(code as string, wanted.Code, StringComparison.Ordinal);
        IReadOnlyList<EvaluationFired> fired = onCode || string.Equals(Unmet, subject.Name, StringComparison.Ordinal)
            ? [new EvaluationFired("watch", 1, "Alert", "the rule matched", GenericResult.Success())]
            : [];
        return Task.FromResult(GenericResult<EvaluationReport>.Success(new EvaluationReport(fired.Count, fired, [])));
    }

    private async Task<IGenericResult<EvaluationReport>> Unanswered(CancellationToken cancellationToken)
    {
        await (StopsWhenCancelled ? _never.Task.WaitAsync(cancellationToken) : _never.Task).ConfigureAwait(false);
        return GenericResult<EvaluationReport>.Success(new EvaluationReport(0, [], []));
    }

    public Task<IGenericResult<EvaluationReport>> Judge(
        EvaluationSubject subject, IReadOnlyList<IEvaluationDefinition> evaluations, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Evaluating a run never judges a held set of evaluations.");

    public IReadOnlyList<EvaluationMatch> Holds(
        EvaluationSubject subject, IReadOnlyList<IEvaluationDefinition> evaluations, IReadOnlyDictionary<string, object?> values, string escalation) =>
        throw new NotSupportedException("Evaluating a run never asks which rules hold a result policy.");
}
