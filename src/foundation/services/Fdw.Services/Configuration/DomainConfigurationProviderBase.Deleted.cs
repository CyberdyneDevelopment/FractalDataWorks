using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration.Logging;

namespace Fdw.Services.Configuration;

// The deleted members of a domain and bringing one back (FDW-9987). A delete marks a member's rows and leaves them current; a restore closes that
// version and writes the same record again as a new one, so the history keeps when the member was deleted and when it came back.
public abstract partial class DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>
{
    /// <summary>Reads the members that are deleted, each as it was when it was deleted, from the store and never from a cache.</summary>
    /// <remarks>Protected, as <see cref="ChangeStored"/> is: a domain offers it only when its records can be read whole inside a unit.</remarks>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The deleted members in name order, empty when there are none; otherwise why they could not be read.</returns>
    protected async Task<IGenericResult<IReadOnlyList<TImplementationConfiguration>>> GetStoredDeleted(CancellationToken ct = default)
    {
        var unit = await BeginWriteScope(ct).ConfigureAwait(false);
        if (unit.IsFailure) return unit.ToNewResult<IReadOnlyList<TImplementationConfiguration>>();

        await using var scope = unit.Value!;
        var read = await DeletedMembers(scope, ct).ConfigureAwait(false);
        await scope.Rollback(ct).ConfigureAwait(false);
        return read;
    }

    /// <summary>Brings a deleted member back under the id it had, with the record it had when it was deleted.</summary>
    /// <remarks>
    /// <para>
    /// Refused when another member took its name since. What other domains held about the member was removed with it and does not come back; a
    /// member of a domain that places its members is placed as a new one is.
    /// </para>
    /// <para>The deleted version is closed by its Physical key, so of two restores of one member at the same time only one writes.</para>
    /// </remarks>
    /// <param name="id">The member's durable id.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The record as it was written; otherwise why nothing was.</returns>
    protected async Task<IGenericResult<TImplementationConfiguration>> RestoreStored(Guid id, CancellationToken ct = default)
    {
        var unit = await BeginWriteScope(ct).ConfigureAwait(false);
        if (unit.IsFailure) return unit.ToNewResult<TImplementationConfiguration>();

        await using var scope = unit.Value!;
        var restored = await RestoreIn(id, scope, ct).ConfigureAwait(false);
        if (restored.IsFailure)
        {
            await scope.Rollback(ct).ConfigureAwait(false);
            return restored;
        }

        var committed = await scope.Commit(ct).ConfigureAwait(false);
        return committed.IsSuccess ? restored : committed.ToNewResult<TImplementationConfiguration>();
    }

    private async Task<IGenericResult<IReadOnlyList<TImplementationConfiguration>>> DeletedMembers(ConfigurationWriteScope unit, CancellationToken ct)
    {
        var rows = await unit.Read<IEnumerable<TDomain>>(_commands.ListDeleted(DataStoreName, PathName), Target, ct).ConfigureAwait(false);
        if (rows.IsFailure) return rows.ToNewResult<IReadOnlyList<TImplementationConfiguration>>();

        var members = new List<TImplementationConfiguration>();
        foreach (var row in rows.Value ?? [])
        {
            var record = await DeletedRecord(row, unit, ct).ConfigureAwait(false);
            if (record.IsFailure || record.Value is not { } member) return record.ToNewResult<IReadOnlyList<TImplementationConfiguration>>();
            members.Add(member);
        }

        DefaultConfigurationProviderLog.DeletedMembersRead(_logger, typeof(TImplementationConfiguration).Name, members.Count);
        return GenericResult<IReadOnlyList<TImplementationConfiguration>>.Success(members);
    }

    private async Task<IGenericResult<TImplementationConfiguration>> RestoreIn(Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        // The fields before the record: a member restored and deleted again in between leaves these fields those of a closed version, and the
        // close below then fails, where the other order would write an old record.
        var fields = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            _commands.GetDeleted(DataStoreName, PathName, id), Target, ct).ConfigureAwait(false);
        if (fields.IsFailure) return fields.ToNewResult<TImplementationConfiguration>();

        var rows = await unit.Read<IEnumerable<TDomain>>(_commands.GetDeleted(DataStoreName, PathName, id), Target, ct).ConfigureAwait(false);
        if (rows.IsFailure) return rows.ToNewResult<TImplementationConfiguration>();
        if (fields.Value?.FirstOrDefault() is not { } stored || rows.Value?.FirstOrDefault() is not { } row)
            return GenericResult<TImplementationConfiguration>.Failure(
                DefaultConfigurationProviderLog.RestoreTargetNotFound(_logger, typeof(TImplementationConfiguration).Name, id.ToString()));

        var read = await DeletedRecord(row, unit, ct).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } record) return read;

        var admitted = Admitted(record);
        if (admitted.IsFailure) return admitted.ToNewResult<TImplementationConfiguration>();

        var free = await NameIsFree(row, unit, ct).ConfigureAwait(false);
        if (free.IsFailure) return free.ToNewResult<TImplementationConfiguration>();

        var written = await WriteRestored(row, record, stored, unit, ct).ConfigureAwait(false);
        if (written.IsFailure) return written.ToNewResult<TImplementationConfiguration>();

        DefaultConfigurationProviderLog.MemberRestored(_logger, typeof(TImplementationConfiguration).Name, row.Name, id);
        return GenericResult<TImplementationConfiguration>.Success(record);
    }

    private async Task<IGenericResult> NameIsFree(TDomain row, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var holderOf = NameHolder(row, row.Name, unit.SystemContextTenant);
        if (holderOf.IsFailure) return holderOf;

        var holders = await unit.Read<IEnumerable<TDomain>>(holderOf.Value!, Target, ct).ConfigureAwait(false);
        return holders.IsFailure
            ? holders
            : await CreateTarget(holders.Value?.FirstOrDefault(), row.Id, row.Name, unit, ct).ConfigureAwait(false);
    }

    // The order a re-version writes in (see CurrentDomainRow): the implementation's deleted row closes first, then the domain row, then both are written
    // again, the domain row with the columns the record does not map carried over from the version that was deleted.
    private async Task<IGenericResult> WriteRestored(
        TDomain row, TImplementationConfiguration record, IReadOnlyDictionary<string, object?> stored, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var writable = WritableImplementation(record.Implementation, row.Name);
        if (writable.IsFailure) return writable;
        var superseding = Superseding(row, writable.Value!, moves: false);
        if (superseding.IsFailure) return superseding;
        var domainContainer = unit.Container(PathName, _commands.TableName);
        if (domainContainer.IsFailure) return domainContainer;

        var superseded = await superseding.Value!.Supersede(domainContainer.Value!, stored, unit, ct).ConfigureAwait(false);
        if (superseded.IsFailure) return superseded;

        var closed = await CloseDeletedRow(row, stored, domainContainer.Value!, unit, ct).ConfigureAwait(false);
        if (closed.IsFailure) return closed;

        var written = await unit.Write(_commands.Insert(DataStoreName, PathName, row, Carried(stored)), Target, ct).ConfigureAwait(false);
        if (written.IsFailure) return DomainRowRefused(written, minted: true, row.Name, mayReplace: false);
        if (written.Value?.Written is not { } keys)
            return GenericResult.Failure(DefaultConfigurationProviderLog.WriteReturnedNoRow(_logger, _commands.TableName));

        unit.RecordNewRow(keys);
        var saved = await writable.Value!.Save(record, domainContainer.Value!, keys, unit, ct).ConfigureAwait(false);
        return saved.IsFailure
            ? saved
            : await AfterImplementationSaved(record, row.Name, row.Id, MintedAction, unit, ct).ConfigureAwait(false);
    }

    // Closes the deleted version that was read, and fails when it is no longer the current one: another restore closed it first.
    private async Task<IGenericResult> CloseDeletedRow(
        TDomain row, IReadOnlyDictionary<string, object?> stored, IDataContainer domainContainer, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (ConfigurationKeys.FieldOf(domainContainer.Keys, "Physical") is not { } physical)
            return GenericResult.Failure(DefaultConfigurationProviderLog.ContainerKeyNotDeclared(_logger, domainContainer.Name, "Physical"));
        if (!stored.TryGetValue(physical, out var version) || version is null)
            return GenericResult.Failure(DefaultConfigurationProviderLog.VersionValueMissing(_logger, domainContainer.Name, physical));

        return await unit.Write(
            _commands.RetireVersion(
                DataStoreName,
                PathName,
                new Dictionary<string, object?>(StringComparer.Ordinal) { [_commands.IdColumnName] = row.Id },
                new Dictionary<string, object?>(StringComparer.Ordinal) { [physical] = version }),
            Target,
            ct).ConfigureAwait(false);
    }

    // The record a deleted member had, with what its domain row holds. A deleted domain row whose implementation has no deleted row is a broken member, and is
    // refused rather than left out of a list that would then look complete.
    private async Task<IGenericResult<TImplementationConfiguration>> DeletedRecord(TDomain row, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var participant = StoredReader(row);
        if (participant.IsFailure || participant.Value is not { } reader) return participant.ToNewResult<TImplementationConfiguration>();

        var record = await reader.ReadDeleted(row.Id, unit, ct).ConfigureAwait(false);
        if (record.IsFailure) return record.ToNewResult<TImplementationConfiguration>();

        return record.Value is { } found
            ? await ComposeStored(row, found, ct).ConfigureAwait(false)
            : GenericResult<TImplementationConfiguration>.Failure(
                DefaultConfigurationProviderLog.DeletedRecordMissing(_logger, typeof(TImplementationConfiguration).Name, row.Name, row.Id));
    }
}
