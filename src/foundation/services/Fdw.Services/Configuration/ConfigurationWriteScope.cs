using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Conventions;

namespace Fdw.Services.Configuration;

/// <summary>
/// The writes that make up one configuration record, as a single unit: a row and every child that
/// hangs from it commit together or not at all.
/// </summary>
/// <remarks>
/// Why this exists rather than the providers calling the gateway directly: a record is a row plus its
/// children, written by several statements and, for a domain record, by two providers. Written one
/// statement at a time each commits on its own, so a failure part way through leaves a record that is
/// half in the database and can never be composed back. It also records every container it writes to,
/// because a write inside a transaction does not invalidate the gateway's cache the way a direct write
/// does — the cached reads have to be dropped after the commit, and only for the containers the commit
/// actually changed.
/// </remarks>
public sealed class ConfigurationWriteScope : IAsyncDisposable
{
    private readonly IDataGatewayTransaction _transaction;
    private readonly IConfigurationGateway _gateway;
    private readonly string _dataStoreName;
    private readonly ILogger _logger;
    private readonly List<DataStoreTarget> _written = [];
    private readonly List<Func<CancellationToken, Task<IGenericResult>>> _afterCommit = [];
    private readonly List<IReadOnlyDictionary<string, object?>> _newRows = [];

    private ConfigurationWriteScope(IDataGatewayTransaction transaction, IConfigurationGateway gateway, string dataStoreName, ILogger logger)
    {
        _transaction = transaction;
        _gateway = gateway;
        _dataStoreName = dataStoreName;
        _logger = logger;
    }

    /// <summary>
    /// What the write now running in this unit records of the children it removes (FDW-8006): set by the domain provider whose write it is,
    /// when that provider observes child removals, and put back when the write ends; null otherwise, and nothing is recorded.
    /// </summary>
    internal ConfigurationChildRemovals? Removals { get; set; }

    /// <summary>The scope one domain's writes in this unit stay in (FDW-10410); null when they are held to none.</summary>
    internal ConfigurationUnitBounds? Bounds { get; set; }

    /// <summary>The tenant the context writing through this unit carries when it is a system context, or null (FDW-10867).</summary>
    internal Guid? SystemContextTenant => _gateway.SystemContextTenant;

    /// <summary>The tenant the context writing through this unit acts in, or null (FDW-10939).</summary>
    internal Guid? ActiveTenant => _gateway.ActiveTenant;

    /// <summary>Records that a domain row was written new in this unit, so no row of its implementation can hang from its keys yet (FDW-9458).</summary>
    /// <param name="keys">The key values the domain row's write returned.</param>
    internal void RecordNewRow(IReadOnlyDictionary<string, object?> keys) => _newRows.Add(keys);

    /// <summary>Gets whether a domain row with these key values was written new in this unit.</summary>
    /// <remarks>
    /// An implementation row saved under such a row replaces nothing: a read of the current rows under its key finds none, and under the row policy it is a scan
    /// that asks for a lock on every member's row, after the domain row is already held (FDW-9458).
    /// </remarks>
    /// <param name="keys">The key values of the domain row the implementation row hangs from.</param>
    /// <returns>True when a domain row with exactly these key values was recorded by <see cref="RecordNewRow"/>.</returns>
    internal bool IsNewRow(IReadOnlyDictionary<string, object?> keys)
        => _newRows.Exists(recorded => recorded.Count == keys.Count
            && recorded.All(pair => keys.TryGetValue(pair.Key, out var value) && Equals(pair.Value, value)));

    /// <summary>Opens a unit of work over a store.</summary>
    /// <remarks>
    /// Who may call it: a service that owns its own unit, one that writes several rows plus a record of its own in one commit (the data configuration rule service writes a rule, its
    /// values and its audit entry together; FDW-7248) and takes the gateway and the store from its own settings. A top-level named configuration does not: it is written by its
    /// domain provider's Save, Update and Delete, which open the unit themselves (<c>BeginWriteScope</c>) and apply version-on-write and the cache invalidation. The unit's commit
    /// drops the gateway's cached reads of every container the unit wrote; a transaction opened on the gateway directly does not, so a read after such a write can answer from before it.
    /// </remarks>
    /// <param name="gateway">The gateway onto <paramref name="dataStoreName"/>.</param>
    /// <param name="dataStoreName">The configuration connection the rows live on.</param>
    /// <param name="logger">Logger of the caller.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>The open scope, or the failure that prevented it: a store that cannot hold a transaction refuses here, and the caller fails with it.</returns>
    public static async Task<IGenericResult<ConfigurationWriteScope>> Begin(
        IConfigurationGateway gateway,
        string dataStoreName,
        ILogger logger,
        CancellationToken ct)
    {
        var transaction = await gateway.BeginTransaction(dataStoreName, ct).ConfigureAwait(false);
        return transaction.IsSuccess && transaction.Value is { } opened
            ? GenericResult<ConfigurationWriteScope>.Success(new ConfigurationWriteScope(opened, gateway, dataStoreName, logger))
            : transaction.ToNewResult<ConfigurationWriteScope>();
    }

    /// <summary>Runs one write of this record inside the unit of work.</summary>
    internal async Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken ct)
    {
        _written.Add(target);
        return await _transaction.Execute<T>(command, target, ct).ConfigureAwait(false);
    }

    /// <summary>Runs one configuration write -- a save or a retire -- and returns the key values it reports.</summary>
    public async Task<IGenericResult<ConfigurationWriteResult>> Write(IDataCommand command, DataStoreTarget target, CancellationToken ct)
    {
        _written.Add(target);
        return await _transaction.Execute<ConfigurationWriteResult>(command, target, ct).ConfigureAwait(false);
    }

    /// <summary>The loaded container <paramref name="containerName"/> on <paramref name="pathName"/> of this unit's store.</summary>
    public IGenericResult<IDataContainer> Container(string pathName, string containerName)
    {
        var store = _gateway.DataStores.FirstOrDefault(s => string.Equals(s.Name, _dataStoreName, StringComparison.Ordinal));
        if (store is null)
            return GenericResult<IDataContainer>.Failure(
                DefaultConfigurationProviderLog.DataStoreNotFound(_logger, containerName, _dataStoreName));

        var path = store.Path(pathName);
        if (path.IsFailure || path.Value is null)
            return GenericResult<IDataContainer>.Failure(
                DefaultConfigurationProviderLog.PathNotFound(_logger, containerName, pathName, _dataStoreName));

        var container = path.Value.Container(containerName);
        return container.IsSuccess && container.Value is not null
            ? GenericResult<IDataContainer>.Success(container.Value)
            : GenericResult<IDataContainer>.Failure(
                DefaultConfigurationProviderLog.ContainerNotFoundInStore(_logger, containerName, containerName, _dataStoreName));
    }

    /// <summary>
    /// The values of the Foreign key <paramref name="childContainer"/> declares to <paramref name="parent"/>,
    /// taken from the parent row's key values: each key field gets the value of the field it references.
    /// </summary>
    /// <remarks>The key is the child's owner key to the parent; see <see cref="OwnerBinding"/>.</remarks>
    public IGenericResult<IReadOnlyDictionary<string, object?>> ForeignKeyValues(
        IDataContainer parent, string childContainer, IReadOnlyDictionary<string, object?> parentKeyValues)
    {
        var binding = OwnerBinding(_logger, parent, childContainer);
        if (binding.IsFailure) return binding.ToNewResult<IReadOnlyDictionary<string, object?>>();

        var key = binding.Value!.Key;
        var values = new Dictionary<string, object?>(key.KeyFields.Count, StringComparer.Ordinal);
        foreach (var keyField in key.KeyFields)
        {
            if (keyField.ReferencedField is not { } referenced || !parentKeyValues.TryGetValue(referenced.Name, out var value))
                return GenericResult<IReadOnlyDictionary<string, object?>>.Failure(
                    DefaultConfigurationProviderLog.ReferencedValueMissing(
                        _logger, key.KeyName, childContainer, parent.Name, keyField.ReferencedField?.Name ?? LogPlaceholders.Unresolved));
            values[keyField.LocalField.Name] = value;
        }

        DefaultConfigurationProviderLog.ForeignKeyFilled(
            _logger, key.KeyName, childContainer, parent.Name, Describe(values));
        return GenericResult<IReadOnlyDictionary<string, object?>>.Success(values);
    }

    /// <summary>The Foreign key by which rows of <paramref name="childContainer"/> hang from <paramref name="parent"/>.</summary>
    /// <remarks>
    /// It is the one key the parent's configuration lists among the keys referencing it
    /// (<see cref="IDataContainer.ReferencingKeys"/>) whose owner is the child's container and which the
    /// container DECLARES as its owner key (<see cref="IContainerKey.IsOwner"/>, FDW-4240): such a key may
    /// reference the parent's Physical key (the child hangs from one version) or its Logical key (the child
    /// hangs from the parent's durable Id and is read under the parent's current version). A container that
    /// declares no owner key keeps the earlier rule: the key that references the parent's Physical key. A key
    /// that references the parent's Logical key without being declared the owner cites that record (a node's
    /// parent node, say) and does not hold the child. None, or more than one, is a failure: which key holds
    /// the owner is configuration, never a choice made here.
    /// </remarks>
    internal static IGenericResult<ReferencingKeyBinding> OwnerBinding(ILogger logger, IDataContainer parent, string childContainer)
    {
        var referencing = parent.ReferencingKeys;
        if (referencing.IsFailure) return referencing.ToNewResult<ReferencingKeyBinding>();

        var ofChild = referencing.Value!
            .Where(b => string.Equals(b.Owner.Name, childContainer, StringComparison.Ordinal) && b.Key.KeyFields.Count > 0)
            .ToList();

        // A declared owner key decides, whichever key of the parent it references.
        var bindings = ofChild.Where(b => b.Key.IsOwner).ToList();
        if (bindings.Count == 0)
        {
            if (parent.PhysicalKeyField() is null)
                return GenericResult<ReferencingKeyBinding>.Failure(
                    DefaultConfigurationProviderLog.PhysicalKeyNotDeclared(logger, parent.Name, childContainer));

            // No key is declared the owner here, so the one rule the read side also uses (DataContainerOwnership, FDW-4644) picks the key to
            // the parent's Physical key.
            bindings = ofChild.Where(b => b.Key.HoldsOwnerUnder(parent)).ToList();
        }
        if (bindings.Count == 0)
            return GenericResult<ReferencingKeyBinding>.Failure(
                DefaultConfigurationProviderLog.NoForeignKeyToParent(logger, childContainer, parent.Name));
        if (bindings.Count > 1)
            return GenericResult<ReferencingKeyBinding>.Failure(
                DefaultConfigurationProviderLog.AmbiguousForeignKeyToParent(logger, childContainer, parent.Name, bindings.Count));

        return GenericResult<ReferencingKeyBinding>.Success(bindings[0]);
    }

    /// <summary>Whether the owner key holds the parent's durable Id rather than the key of the parent's own row.</summary>
    /// <param name="parent">The parent container.</param>
    /// <param name="ownerKey">The child's owner key to the parent, from <see cref="OwnerBinding"/>.</param>
    /// <returns>True when the key references a field of the parent other than its Physical key field: the children then outlive the parent's versions.</returns>
    internal static bool HoldsDurableId(IDataContainer parent, IContainerKey ownerKey)
        => ownerKey.KeyFields.Count > 0
            && ownerKey.KeyFields[0].ReferencedField is { } referenced
            && !string.Equals(referenced.Name, ConfigurationKeys.FieldOf(parent.Keys, "Physical"), StringComparison.Ordinal);

    /// <summary>Field=value pairs for a trace line.</summary>
    internal static string Describe(IReadOnlyDictionary<string, object?> values)
        => string.Join(", ", values.Select(v => $"{v.Key}={v.Value}"));

    /// <summary>Reads inside the unit of work, on the connection holding its locks.</summary>
    /// <remarks>
    /// A record's own rows are read back mid-operation -- to find what a delete must retire, or
    /// whether a name already has a domain row. Reading those through the gateway instead would use a
    /// second connection, which blocks on the locks this unit is holding and waits until the command
    /// times out. Nothing is recorded for invalidation: a read changes nothing. A command that is not a query is
    /// refused, since a write run here would drop no cached read of what it changed (FDW-4782); a write goes
    /// through <see cref="Write"/> or the scope's other write paths.
    /// </remarks>
    public Task<IGenericResult<T>> Read<T>(IDataCommand command, DataStoreTarget target, CancellationToken ct)
    {
        return command is IQueryCommand
            ? _transaction.Execute<T>(command, target, ct)
            : Task.FromResult<IGenericResult<T>>(GenericResult<T>.Failure(
                DefaultConfigurationProviderLog.WriteScopeReadNotAQuery(_logger, command.CommandType, target.Container)));
    }

    /// <summary>Runs one write whose row type is only known at runtime inside the unit of work.</summary>
    internal async Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken ct)
    {
        _written.Add(target);
        return await _transaction.Execute(command, target, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Commits every write in the unit, then drops the cached reads for the containers it changed.
    /// </summary>
    /// <remarks>
    /// Invalidating after the commit and not before: a rolled-back unit changed nothing, so dropping
    /// its cache entries would evict answers that are still true.
    /// </remarks>
    public async Task<IGenericResult> Commit(CancellationToken ct)
    {
        var committed = await _transaction.Commit(ct).ConfigureAwait(false);
        if (committed.IsFailure) return committed;

        for (var i = 0; i < _written.Count; i++)
            _gateway.InvalidateCachedResults(_written[i]);

        foreach (var work in _afterCommit)
        {
            var done = await work(ct).ConfigureAwait(false);
            if (done.IsFailure) return done;
        }

        return GenericResult.Success();
    }

    /// <summary>
    /// Adds work that runs after the unit commits, in its own unit, and only if it commits (FDW-8411): a write that must not run on this unit's session.
    /// </summary>
    /// <remarks>
    /// The work is not atomic with the unit. When it fails, <see cref="Commit"/> answers its failure although this unit's writes stand, so the work must answer
    /// a failure that says so. A unit that rolls back runs none of it.
    /// </remarks>
    /// <param name="work">The work, given the commit's cancellation token.</param>
    public void AfterCommit(Func<CancellationToken, Task<IGenericResult>> work) => _afterCommit.Add(work);

    /// <summary>Runs work in a unit of its own on this unit's store, committing it when the work succeeds and rolling it back when it does not (FDW-8740).</summary>
    /// <remarks>
    /// For work that must not run on this unit's session: a unit takes the session of whoever is acting when it begins, so work that needs another one (the platform's, to
    /// reach rows the caller's tenant cannot see) begins its own unit inside that session's scope, which the caller of this method opens around the call. It is meant for
    /// <see cref="AfterCommit"/>: the new unit is not atomic with this one.
    /// </remarks>
    /// <param name="work">The work, given the new unit.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>Success once the work has committed; otherwise the failure that stopped it, with nothing of it written.</returns>
    public async Task<IGenericResult> InOwnUnit(Func<ConfigurationWriteScope, Task<IGenericResult>> work, CancellationToken ct)
    {
        var begun = await Begin(_gateway, _dataStoreName, _logger, ct).ConfigureAwait(false);
        if (begun.IsFailure || begun.Value is not { } own) return begun;

        await using (own.ConfigureAwait(false))
        {
            var done = await work(own).ConfigureAwait(false);
            if (done.IsFailure)
            {
                await own.Rollback(ct).ConfigureAwait(false);
                return done;
            }

            return await own.Commit(ct).ConfigureAwait(false);
        }
    }

    /// <summary>Abandons every write in the unit.</summary>
    /// <remarks>
    /// The failure that caused the rollback is what the caller returns, so a rollback that itself
    /// fails is logged here rather than replacing it — losing the original would leave the caller
    /// reporting the cleanup instead of the cause.
    /// </remarks>
    public async Task Rollback(CancellationToken ct)
    {
        var rolledBack = await _transaction.Rollback(ct).ConfigureAwait(false);
        if (rolledBack.IsFailure)
            DefaultConfigurationProviderLog.WriteScopeRollbackFailed(_logger, rolledBack.FailureReason().Message);
    }

    /// <summary>Disposes the transaction, which rolls it back if it was never committed.</summary>
    public ValueTask DisposeAsync() => _transaction.DisposeAsync();
}
