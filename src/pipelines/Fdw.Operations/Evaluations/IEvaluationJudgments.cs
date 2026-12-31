using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Evaluations;

/// <summary>The last judgment of each evaluation on each subject (FDW-9499), kept in the operational store.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
internal interface IEvaluationJudgments
{
    /// <summary>Keeps a judgment as the last one of its evaluation on its subject. When no rule fired, the last fire kept before stays.</summary>
    /// <param name="judgment">The judgment.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or a failure when it could not be read or kept.</returns>
    Task<Result> Keep(EvaluationJudgment judgment, CancellationToken cancellationToken = default);
}
