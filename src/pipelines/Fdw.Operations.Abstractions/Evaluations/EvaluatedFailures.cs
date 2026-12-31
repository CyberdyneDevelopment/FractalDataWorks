using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The failure of an <c>Evaluate</c> (FDW-7477): the run's own failure, with its code, messages, chain and details
/// unchanged, and what its evaluations came to added to the details.
/// </summary>
public static class EvaluatedFailures
{
    /// <summary>The key of the failure's details that holds the <see cref="EvaluationFindings"/>.</summary>
    public const string FindingsKey = "evaluationFindings";

    /// <summary>Adds what the evaluations came to onto a run's failure.</summary>
    /// <param name="failure">The run's failure.</param>
    /// <param name="findings">What its evaluations came to.</param>
    /// <returns>The failure with its Code, messages and chain unchanged and the findings in its details.</returns>
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(failure))]
    public static Failure Carrying(Failure failure, EvaluationFindings findings) => failure.WithDetails(ResultDetails.Create(FindingsKey, findings));

    /// <summary>Adds what the evaluations came to onto a run's cancel.</summary>
    /// <param name="cancelled">The run's cancel.</param>
    /// <param name="findings">What its evaluations came to.</param>
    /// <returns>The cancel with its messages and chain unchanged and the findings in its details.</returns>
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(cancelled))]
    public static Cancelled Carrying(Cancelled cancelled, EvaluationFindings findings) => cancelled.WithDetails(ResultDetails.Create(FindingsKey, findings));

    /// <summary>Reads what the evaluations came to from the failure of an <c>Evaluate</c>.</summary>
    /// <param name="failure">The failed result.</param>
    /// <returns>
    /// The findings the failed <c>Evaluate</c> carries. Findings with three empty lists mean nothing fired and nothing was left unmeasured or unjudged: either every
    /// figure was judged and no rule matched, or there was no figure to judge, as for a pipeline refused before it ran. Null means the failure carries no
    /// findings at all: it is not an <c>Evaluate</c>'s failure, or it is a component's <c>Evaluate</c> that its caller cancelled, which answers without them.
    /// </returns>
    public static EvaluationFindings? FindingsOf(Result failure)
    {
        foreach (var details in failure.DetailsChain)
        {
            if (details.Data.TryGetValue(FindingsKey, out var carried)
                && carried is EvaluationFindings findings)
            {
                return findings;
            }
        }

        return null;
    }
}
