using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Audit;

/// <summary>
/// How an administrative change that has already taken effect is recorded (FDW-7895).
/// </summary>
public static class AdministrativeAuditExtensions
{
    /// <summary>
    /// Records a change that has already been written, to the end, whatever the caller's cancellation token says.
    /// </summary>
    /// <param name="audit">The audit the change is recorded in.</param>
    /// <param name="entry">What was changed.</param>
    /// <returns>Success when the change was recorded; otherwise the reason it was not.</returns>
    /// <remarks>
    /// Why <see cref="CancellationToken.None"/>: the change is already in effect, so a cancel can no longer stop it, only its record.
    /// A record cut short would leave a written change unaudited and answered as cancelled. Recording what took effect is not the
    /// caller's to cancel, as an undo is not (FDW-7830). A caller that records inside the same unit as the write, before its commit,
    /// still uses <see cref="IAdministrativeAudit.Record"/> with its own token: a cancel there rolls the change back with its record.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [AnswersNoCancel]
    [RunsToCompletion("The change is committed; a stop would leave it without its audit record.")]
    public static Task<Result> RecordCommitted(this IAdministrativeAudit audit, AdministrativeChangeEntry entry)
        => audit.Record(entry, CancellationToken.None);
}
