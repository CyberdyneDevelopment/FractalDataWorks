using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// What the evaluations of one run came to (FDW-7477): every flow of the run adds what it judged, and an <c>Evaluate</c> answers with it. Safe to add to from
/// flows that run at the same time.
/// </summary>
public sealed class RunEvaluationFindings
{
    private readonly Lock _gate = new();
    private readonly List<EvaluationFired> _fired = [];
    private readonly List<EvaluationNotMeasured> _notMeasured = [];
    private readonly List<EvaluationNotJudged> _notJudged = [];

    /// <summary>
    /// Adds what judging one subject's figures came to: the rules of its report and the evaluations that could not judge it (FDW-9496, each as not judged, naming the evaluation),
    /// or that the figures were not judged.
    /// </summary>
    /// <param name="subjectName">The subject whose figures were judged.</param>
    /// <param name="judged">The evaluator's answer.</param>
    public void Add(string subjectName, IGenericResult<EvaluationReport> judged)
    {
        if (!judged.IsSuccess || judged.Value is null)
        {
            NotJudged(subjectName, judged.NoValueReason().Message);
            return;
        }

        lock (_gate)
        {
            _fired.AddRange(judged.Value.Fired);
            _notMeasured.AddRange(judged.Value.NotMeasured);
            _notJudged.AddRange(judged.Value.NotJudged.Select(unjudged => new EvaluationNotJudged(subjectName, string.Concat(unjudged.EvaluationName, ": ", unjudged.Detail))));
        }
    }

    /// <summary>Adds figures that could not be judged.</summary>
    /// <param name="subjectName">The subject.</param>
    /// <param name="reason">Why.</param>
    public void NotJudged(string subjectName, string reason)
    {
        lock (_gate)
        {
            _notJudged.Add(new EvaluationNotJudged(subjectName, reason));
        }
    }

    /// <summary>What was collected so far.</summary>
    /// <returns>The findings; what is added later is not in them.</returns>
    public EvaluationFindings Snapshot()
    {
        lock (_gate)
        {
            return new EvaluationFindings([.. _fired], [.. _notMeasured], [.. _notJudged]);
        }
    }

    /// <summary>The answer of a run that succeeded: its value with what was collected so far.</summary>
    /// <typeparam name="TValue">What the run answers with.</typeparam>
    /// <param name="value">The run's value.</param>
    /// <returns>The answer; what is added later is not in it.</returns>
    public Evaluated<TValue> Answer<TValue>(TValue value)
    {
        var found = Snapshot();
        return new Evaluated<TValue>(value, found.Fired, found.NotMeasured, found.NotJudged);
    }
}
