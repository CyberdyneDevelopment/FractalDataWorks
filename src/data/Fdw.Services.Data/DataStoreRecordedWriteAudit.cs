using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Keeps the record of writes by non-members of an item's owner, the platform administrator's override among them, in the administrative audit
/// (FDW-7990).
/// </summary>
/// <remarks>
/// <para>
/// The record is kept before the write. The audit table is in the operational database and the data store in the configuration database, so the
/// two cannot be one transaction, and a record made between a save and its commit could wait on the save's own locks. A write whose record
/// cannot be kept is therefore not made, and a write that fails after its record was kept is marked by a second entry. The record can say a
/// change was made that was not; it never misses one that was.
/// </para>
/// <para>
/// Every use is a call to <see cref="Record"/> before the write and to <see cref="Settle{TResult}"/> with what the write answered. Both do
/// nothing for a write that has nothing to record.
/// </para>
/// </remarks>
internal sealed class DataStoreRecordedWriteAudit
{
    private readonly IAdministrativeAudit _audit;
    private readonly ILogger<DataStoreRecordedWriteAudit> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreRecordedWriteAudit"/> class.</summary>
    /// <param name="audit">The administrative audit.</param>
    /// <param name="logger">The logger.</param>
    internal DataStoreRecordedWriteAudit(IAdministrativeAudit audit, ILogger<DataStoreRecordedWriteAudit>? logger)
    {
        _audit = audit;
        _logger = logger ?? NullLogger<DataStoreRecordedWriteAudit>.Instance;
    }

    /// <summary>Records what a write is about to change past an owner, all or none.</summary>
    /// <param name="writes">One for each path or container to record; none when the write has nothing to record.</param>
    /// <param name="cancellationToken">Cancels the record, and with it the write.</param>
    /// <returns>Success when the record is kept or there is nothing to record; otherwise why it was not, and the write must not be made.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result> Record(IReadOnlyList<DataStoreRecordedWrite> writes, CancellationToken cancellationToken = default)
    {
        if (writes.Count == 0) return Result.Succeeded();

        var recorded = await _audit.RecordAll(
            [.. writes.Select(write => Entry(write, write.ChangeKind, null))], cancellationToken).ConfigureAwait(false);
        // A cancelled record passes up as it is: it is not a record that could not be kept.
        if (recorded.IsCancelled) return recorded;
        if (recorded.IsFailure)
        {
            return recorded.Caused(DataStoreItemOwnershipLog<DataStoreRecordedWriteAudit>.WriteNotRecorded(
                _logger, writes[0].UserId, Describe(writes), recorded.FailureReason().Message));
        }

        DataStoreItemOwnershipLog<DataStoreRecordedWriteAudit>.WriteRecorded(_logger, writes[0].UserId, Describe(writes));
        return recorded;
    }

    /// <summary>Marks the record of a write that failed after it was recorded.</summary>
    /// <param name="writes">What was recorded for the write.</param>
    /// <param name="written">What the write answered.</param>
    /// <returns><paramref name="written"/>, as it is.</returns>
    /// <remarks>
    /// Takes no cancellation token: the write has already ended, a canceled one included, and the entry that says it failed must still be kept.
    /// An entry that cannot be kept is logged at Error, and the first entry stands.
    /// </remarks>
    [RunsToCompletion("The write is made or has failed; a stop would leave its record wrong.")]
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(written))]
    internal async Task<Result> Settle(IReadOnlyList<DataStoreRecordedWrite> writes, Result written)
    {
        if (written.IsFailure || written.IsCancelled)
        {
            await MarkFailed(writes, written.IsFailure ? written.FailureReason().Message : written.CurrentMessage ?? string.Empty).ConfigureAwait(false);
        }

        return written;
    }

    /// <summary>Marks the record of a write that failed after it was recorded.</summary>
    /// <typeparam name="T">The type of the value the write answers.</typeparam>
    /// <param name="writes">What was recorded for the write.</param>
    /// <param name="written">What the write answered.</param>
    /// <returns><paramref name="written"/>, as it is.</returns>
    /// <remarks>
    /// Why a failure or a cancel and not "not a success": a write that answered None did not fail, as a 1.x success holding null did not
    /// (FDW-8212). Takes no cancellation token, as <see cref="Settle(IReadOnlyList{DataStoreRecordedWrite}, Result)"/> takes none.
    /// </remarks>
    [RunsToCompletion("The write is made or has failed; a stop would leave its record wrong.")]
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(written))]
    internal async Task<Result<T>> Settle<T>(IReadOnlyList<DataStoreRecordedWrite> writes, Result<T> written)
    {
        if (written.IsFailure || written.IsCancelled)
        {
            await MarkFailed(writes, written.IsFailure ? written.FailureReason().Message : written.CurrentMessage ?? string.Empty).ConfigureAwait(false);
        }

        return written;
    }

    // Why one marking for both: the unions share no type a constraint could take (FDW-8212), and the marking reads only why the write failed.
    [RunsToCompletion("The write has failed; a stop would leave its record saying it succeeded.")]
    private async Task MarkFailed(IReadOnlyList<DataStoreRecordedWrite> writes, string reason)
    {
        if (writes.Count == 0) return;

        DataStoreItemOwnershipLog<DataStoreRecordedWriteAudit>.RecordedWriteFailed(_logger, writes[0].UserId, Describe(writes), reason);
        var marked = await _audit.RecordAll(
            [.. writes.Select(write => Entry(
                write, string.Concat(write.ChangeKind, DataStoreRecordedActions.FailedSuffix), DataStoreRecordedActions.FailedReason))],
            CancellationToken.None).ConfigureAwait(false);

        // The write's own failure is the caller's answer, and this mark only adds to its record.
        marked.LogAndEnd(notMarked => DataStoreItemOwnershipLog<DataStoreRecordedWriteAudit>.WriteFailureNotRecorded(
            _logger, writes[0].UserId, Describe(writes), notMarked.Message));
    }

    // Filed at the level of what allowed the write; who, when and the tenant acted in are the audit's to take from the caller.
    private static AdministrativeChangeEntry Entry(DataStoreRecordedWrite write, string changeKind, string? reason) =>
        new(changeKind, write.ItemKind, write.ItemId.ToString("D", CultureInfo.InvariantCulture), write.Level, null,
            write.OldValue, write.NewValue, reason);

    // What was to be written and whose it is, for the log.
    private static string Describe(IReadOnlyList<DataStoreRecordedWrite> writes) =>
        string.Join("; ", writes.Select(write => $"{write.ChangeKind} of {write.Subject}"));
}
