using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The subjects ExecutionMonitor evaluations watch (FDW-9502). "Nothing happened" has no event of its own, so a sweep in the ETL host (pipelines) and one in the scheduler
/// host (schedules) read these on a timer and judge each one; this contract is what lets a sweep read them without the evaluation domain's own providers.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IExecutionMonitorSubjects
{
    /// <summary>The subjects of one kind that an enabled ExecutionMonitor evaluation is attached to, each once.</summary>
    /// <param name="kind">The kind of subject: a pipeline or a schedule.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The subjects; none when no enabled evaluation is attached to one; a failure when the evaluations or their links cannot be read.</returns>
    Task<Result<IReadOnlyList<WatchedSubject>>> Of(IEvaluationSubjectKind kind, CancellationToken cancellationToken = default);
}
