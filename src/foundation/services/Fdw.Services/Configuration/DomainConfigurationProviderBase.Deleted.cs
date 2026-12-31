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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result<IReadOnlyList<TImplementationConfiguration>>> GetStoredDeleted(CancellationToken ct = default)
    {
        var unit = await BeginWriteScope(ct).ConfigureAwait(false);
        if (!unit.HasSucceeded(out var unitValue)) return unit.PassUp<IReadOnlyList<TImplementationConfiguration>>();

        await using var scope = unitValue!;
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected async Task<Result<TImplementationConfiguration>> RestoreStored(Guid id, CancellationToken ct = default)
    {
        var unit = await BeginWriteScope(ct).ConfigureAwait(false);
        if (!unit.HasSucceeded(out var unitValue)) return unit.PassUp<TImplementationConfiguration>();

        await using var scope = unitValue!;
        var restored = await RestoreIn(id, scope, ct).ConfigureAwait(false);
        if (!restored.IsSuccess)
        {
            await scope.Rollback(ct).ConfigureAwait(false);
            return restored;
        }

        var committed = await scope.Commit(ct).ConfigureAwait(false);
        return committed.IsSuccess ? restored : committed.PassUp<TImplementationConfiguration>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<TImplementationConfiguration>>> DeletedMembers(ConfigurationWriteScope unit, CancellationToken ct)
    {
        var rows = await unit.Read<IEnumerable<TDomain>>(_commands.ListDeleted(DataStoreName, PathName), Target, ct).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue)) return rows.PassUp<IReadOnlyList<TImplementationConfiguration>>();

        var members = new List<TImplementationConfiguration>();
        foreach (var row in rowsValue ?? [])
        {
            var record = await DeletedRecord(row, unit, ct).ConfigureAwait(false);
            if (!record.HasSucceeded(out var recordValue) || recordValue is not { } member) return record.PassUp<IReadOnlyList<TImplementationConfiguration>>();
            members.Add(member);
        }

        DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.DeletedMembersRead(_logger, typeof(TImplementationConfiguration).Name, members.Count);
        return Result<IReadOnlyList<TImplementationConfiguration>>.Succeeded(members);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<TImplementationConfiguration>> RestoreIn(Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        // The fields before the record: a member restored and deleted again in between leaves these fields those of a closed version, and the
        // close below then fails, where the other order would write an old record.
        var fields = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            _commands.GetDeleted(DataStoreName, PathName, id), Target, ct).ConfigureAwait(false);
        if (!fields.HasSucceeded(out var fieldsValue)) return fields.PassUp<TImplementationConfiguration>();

        var rows = await unit.Read<IEnumerable<TDomain>>(_commands.GetDeleted(DataStoreName, PathName, id), Target, ct).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue)) return rows.PassUp<TImplementationConfiguration>();
        if (fieldsValue?.FirstOrDefault() is not { } stored || rowsValue?.FirstOrDefault() is not { } row)
            return Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.RestoreTargetNotFound(_logger, typeof(TImplementationConfiguration).Name, id.ToString()));

        var read = await DeletedRecord(row, unit, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } record) return read;

        var admitted = Admitted(record);
        if (!admitted.IsSuccess) return admitted.PassUp<TImplementationConfiguration>();

        var free = await NameIsFree(row, unit, ct).ConfigureAwait(false);
        if (!free.IsSuccess) return free.PassUp<TImplementationConfiguration>();

        var written = await WriteRestored(row, record, stored, unit, ct).ConfigureAwait(false);
        if (!written.IsSuccess) return written.PassUp<TImplementationConfiguration>();

        DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.MemberRestored(_logger, typeof(TImplementationConfiguration).Name, row.Name, id);
        return Result<TImplementationConfiguration>.Succeeded(record);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> NameIsFree(TDomain row, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var holderOf = NameHolder(row, row.Name, unit.SystemContextTenant);
        if (!holderOf.HasSucceeded(out var holderOfValue)) return holderOf.PassUp();

        var holders = await unit.Read<IEnumerable<TDomain>>(holderOfValue!, Target, ct).ConfigureAwait(false);
        return !holders.HasSucceeded(out var holdersValue)
            ? holders.PassUp()
            : await CreateTarget(holdersValue?.FirstOrDefault(), row.Id, row.Name, unit, ct).ConfigureAwait(false);
    }

    // The order a re-version writes in (see CurrentDomainRow): the implementation's deleted row closes first, then the domain row, then both are written
    // again, the domain row with the columns the record does not map carried over from the version that was deleted.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> WriteRestored(
        TDomain row, TImplementationConfiguration record, IReadOnlyDictionary<string, object?> stored, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var writable = WritableImplementation(record.Implementation, row.Name);
        if (!writable.HasSucceeded(out var writableValue)) return writable.PassUp();
        var superseding = Superseding(row, writableValue!, moves: false);
        if (!superseding.HasSucceeded(out var supersedingValue)) return superseding.PassUp();
        var domainContainer = unit.Container(PathName, _commands.TableName);
        if (!domainContainer.HasSucceeded(out var domainContainerValue)) return domainContainer.PassUp();

        var superseded = await supersedingValue!.Supersede(domainContainerValue!, stored, unit, ct).ConfigureAwait(false);
        if (!superseded.IsSuccess) return superseded;

        var closed = await CloseDeletedRow(row, stored, domainContainerValue!, unit, ct).ConfigureAwait(false);
        if (!closed.IsSuccess) return closed;

        var written = await unit.Write(_commands.Insert(DataStoreName, PathName, row, Carried(stored)), Target, ct).ConfigureAwait(false);
        if (!written.HasSucceeded(out var writtenValue)) return DomainRowRefused(written.PassUp(), minted: true, row.Name, mayReplace: false);
        if (writtenValue?.Written is not { } keys)
            return Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.WriteReturnedNoRow(_logger, _commands.TableName));

        unit.RecordNewRow(keys);
        var saved = await writableValue!.Save(record, domainContainerValue!, keys, unit, ct).ConfigureAwait(false);
        return !saved.IsSuccess
            ? saved.PassUp()
            : await AfterImplementationSaved(record, row.Name, row.Id, MintedAction, unit, ct).ConfigureAwait(false);
    }

    // Closes the deleted version that was read, and fails when it is no longer the current one: another restore closed it first.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CloseDeletedRow(
        TDomain row, IReadOnlyDictionary<string, object?> stored, IDataContainer domainContainer, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (ConfigurationKeys.FieldOf(domainContainer.Keys, "Physical") is not { } physical)
            return Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.ContainerKeyNotDeclared(_logger, domainContainer.Name, "Physical"));
        if (!stored.TryGetValue(physical, out var version) || version is null)
            return Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.VersionValueMissing(_logger, domainContainer.Name, physical));

        return (await unit.Write(
            _commands.RetireVersion(
                DataStoreName,
                PathName,
                new Dictionary<string, object?>(StringComparer.Ordinal) { [_commands.IdColumnName] = row.Id },
                new Dictionary<string, object?>(StringComparer.Ordinal) { [physical] = version }),
            Target,
            ct).ConfigureAwait(false)).WithoutValue();
    }

    // The record a deleted member had, with what its domain row holds. A deleted domain row whose implementation has no deleted row is a broken member, and is
    // refused rather than left out of a list that would then look complete.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<TImplementationConfiguration>> DeletedRecord(TDomain row, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var participant = StoredReader(row);
        if (!participant.HasSucceeded(out var participantValue) || participantValue is not { } reader) return participant.PassUp<TImplementationConfiguration>();

        var record = await reader.ReadDeleted(row.Id, unit, ct).ConfigureAwait(false);
        if (!record.HasSucceeded(out var recordValue)) return record.PassUp<TImplementationConfiguration>();

        return recordValue is { } found
            ? await ComposeStored(row, found, ct).ConfigureAwait(false)
            : Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.DeletedRecordMissing(_logger, typeof(TImplementationConfiguration).Name, row.Name, row.Id));
    }
}
