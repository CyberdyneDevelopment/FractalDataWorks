using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The failure of an <c>Evaluate</c> (FDW-7477; Mike, 2026-11-27: "Failure lists them"): the run's own failure, with its code, messages, chain and details
/// unchanged, and what its evaluations came to added to the details.
/// </summary>
public static class EvaluatedFailures
{
    /// <summary>The key of the failure's details that holds the <see cref="EvaluationFindings"/>.</summary>
    public const string FindingsKey = "evaluationFindings";

    /// <summary>Adds what the evaluations came to onto a run's failure.</summary>
    /// <typeparam name="T">The type of value the <c>Evaluate</c> answers when it succeeds.</typeparam>
    /// <param name="failure">The failed result of the run.</param>
    /// <param name="findings">What its evaluations came to.</param>
    /// <returns>The failure with its Code, messages and chain unchanged and the findings in its details.</returns>
    public static IGenericResult<T> Carrying<T>(IGenericResult failure, EvaluationFindings findings) =>
        GenericResult<T>.WithDetails(failure, ResultDetails.Create(FindingsKey, findings));

    /// <summary>Reads what the evaluations came to from the failure of an <c>Evaluate</c>.</summary>
    /// <param name="failure">The failed result.</param>
    /// <returns>
    /// The findings the failed <c>Evaluate</c> carries. Findings with three empty lists mean nothing fired and nothing was left unmeasured or unjudged: either every
    /// figure was judged and no rule matched, or there was no figure to judge, as for a pipeline refused before it ran. Null means the failure carries no
    /// findings at all: it is not an <c>Evaluate</c>'s failure, or it is a component's <c>Evaluate</c> that its caller cancelled, which answers without them.
    /// </returns>
    public static EvaluationFindings? FindingsOf(IGenericResult failure)
    {
        for (var link = failure; link is not null; link = link.InnerResult)
        {
            if (link.Details is { } details
                && details.Data.TryGetValue(FindingsKey, out var carried)
                && carried is EvaluationFindings findings)
            {
                return findings;
            }
        }

        return null;
    }
}
