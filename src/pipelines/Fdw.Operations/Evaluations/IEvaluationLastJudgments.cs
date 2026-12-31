using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Evaluations;

/// <summary>Reads the last judgment of each evaluation on a subject (FDW-9546), from the operational store the runner keeps them in.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEvaluationLastJudgments
{
    /// <summary>Reads the last judgment of every evaluation judged on a subject, of the tenants the caller reaches.</summary>
    /// <param name="subjectKind">The kind of subject, an option of EvaluationSubjectKinds.</param>
    /// <param name="subjectId">The subject's Id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The last judgments, one per evaluation; empty when none was judged; a failure when the store is not stated or cannot be read.</returns>
    Task<Result<IReadOnlyList<EvaluationLastJudgment>>> Of(string subjectKind, Guid subjectId, CancellationToken cancellationToken = default);
}
