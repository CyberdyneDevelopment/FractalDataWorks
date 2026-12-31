using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Buffering;

namespace Fdw.Operations.Abstractions.Audit;

/// <summary>
/// The one place an administrative change is recorded and read back. Every administrative action calls <see cref="Record"/>;
/// none writes its own row.
/// </summary>
/// <remarks>
/// A change that cannot be recorded fails the action that made it: <see cref="Record"/> answers a failure and the caller
/// returns it, so an administrative change never takes effect unaudited. The record is append only; there is no update and no
/// delete.
/// </remarks>
[MustStayInline("The administrative audit: a change that cannot be recorded fails the action that made it, so the action waits for its record.")]
[MustStayInline("An audit in the same unit of work: a change and its record are written in one unit of work (DataConfigurationRuleService), which commits both or neither.")]
[MustStayInline("An audit that gates a write: the record of a write past an item's owner is kept before the write, and a write whose record cannot be kept is not made (DataStoreRecordedWriteAudit).")]
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAdministrativeAudit
{
    /// <summary>
    /// Records a change the caller has made. The actor and the tenant are the caller's own, from its authentication context.
    /// </summary>
    /// <param name="entry">What was changed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when the change was recorded; otherwise the reason it was not.</returns>
    Task<Result> Record(AdministrativeChangeEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records every entry of one change the caller has made, all or none, in one write (FDW-6372): a change of several members never
    /// leaves some of them recorded. The actor and the tenant are the caller's own, from its authentication context. There is no
    /// default body, because recording the entries one by one would leave the earlier ones written when a later one fails.
    /// </summary>
    /// <param name="entries">What was changed, one entry per member; at least one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when every entry was recorded; otherwise the reason none was.</returns>
    Task<Result> RecordAll(IReadOnlyList<AdministrativeChangeEntry> entries, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads recorded changes, newest first, within the caller's tenant scope.
    /// </summary>
    /// <param name="filter">Which changes, and which page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A page of records, or the reason they could not be read.</returns>
    Task<Result<IPagedResponse<AdministrativeChangeRecord>>> Read(AdministrativeChangeFilter filter, CancellationToken cancellationToken = default);
}
