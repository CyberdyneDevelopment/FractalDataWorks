using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreRecordedWriteAudit"/> class.</summary>
    /// <param name="audit">The administrative audit.</param>
    /// <param name="logger">The logger.</param>
    internal DataStoreRecordedWriteAudit(IAdministrativeAudit audit, ILogger? logger)
    {
        _audit = audit;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Records what a write is about to change past an owner, all or none.</summary>
    /// <param name="writes">One for each path or container to record; none when the write has nothing to record.</param>
    /// <param name="cancellationToken">Cancels the record, and with it the write.</param>
    /// <returns>Success when the record is kept or there is nothing to record; otherwise why it was not, and the write must not be made.</returns>
    internal async Task<IGenericResult> Record(IReadOnlyList<DataStoreRecordedWrite> writes, CancellationToken cancellationToken = default)
    {
        if (writes.Count == 0) return GenericResult.Success();

        var recorded = await _audit.RecordAll(
            [.. writes.Select(write => Entry(write, write.ChangeKind, null))], cancellationToken).ConfigureAwait(false);
        if (!recorded.IsSuccess)
        {
            return GenericResult.Caused(recorded, DataStoreItemOwnershipLog.WriteNotRecorded(
                _logger, writes[0].UserId, Describe(writes), recorded.FailureReason().Message));
        }

        DataStoreItemOwnershipLog.WriteRecorded(_logger, writes[0].UserId, Describe(writes));
        return recorded;
    }

    /// <summary>Marks the record of a write that failed after it was recorded.</summary>
    /// <typeparam name="TResult">What the write answers.</typeparam>
    /// <param name="writes">What was recorded for the write.</param>
    /// <param name="written">What the write answered.</param>
    /// <returns><paramref name="written"/>, as it is.</returns>
    /// <remarks>
    /// Takes no cancellation token: the write has already ended, a canceled one included, and the entry that says it failed must still be kept.
    /// An entry that cannot be kept is logged at Error, and the first entry stands.
    /// </remarks>
    internal async Task<TResult> Settle<TResult>(IReadOnlyList<DataStoreRecordedWrite> writes, TResult written)
        where TResult : IGenericResult
    {
        if (written.IsSuccess || writes.Count == 0) return written;

        DataStoreItemOwnershipLog.RecordedWriteFailed(_logger, writes[0].UserId, Describe(writes), written.FailureReason().Message);
        var marked = await _audit.RecordAll(
            [.. writes.Select(write => Entry(
                write, string.Concat(write.ChangeKind, DataStoreRecordedActions.FailedSuffix), DataStoreRecordedActions.FailedReason))],
            CancellationToken.None).ConfigureAwait(false);
        if (!marked.IsSuccess)
        {
            DataStoreItemOwnershipLog.WriteFailureNotRecorded(_logger, writes[0].UserId, Describe(writes), marked.FailureReason().Message);
        }

        return written;
    }

    // Filed at the level of what allowed the write; who, when and the tenant acted in are the audit's to take from the caller.
    private static AdministrativeChangeEntry Entry(DataStoreRecordedWrite write, string changeKind, string? reason) =>
        new(changeKind, write.ItemKind, write.ItemId.ToString("D", CultureInfo.InvariantCulture), write.Level, null,
            write.OldValue, write.NewValue, reason);

    // What was to be written and whose it is, for the log.
    private static string Describe(IReadOnlyList<DataStoreRecordedWrite> writes) =>
        string.Join("; ", writes.Select(write => $"{write.ChangeKind} of {write.Subject}"));
}
