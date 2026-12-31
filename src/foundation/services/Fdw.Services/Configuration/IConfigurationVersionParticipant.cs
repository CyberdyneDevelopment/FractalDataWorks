using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>
/// An implementation provider that can say which version of a record is current, and retire that version and no other (FDW-8366).
/// </summary>
/// <remarks>
/// Apart from <see cref="IConfigurationSupersedeParticipant{TContract}"/> because only a change that rereads the stored record needs it.
/// </remarks>
/// <typeparam name="TContract">The domain's implementation contract.</typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
internal interface IConfigurationVersionParticipant<TContract> : IConfigurationSupersedeParticipant<TContract>
    where TContract : IImplementationConfiguration
{
    /// <summary>Reads, in the unit, what identifies the current version of a member's record: its declared Physical key and value.</summary>
    /// <param name="domainId">The member's durable id.</param>
    /// <param name="unit">The unit of work.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The version; null when the member has no current record; or why its version cannot be stated.</returns>
    Task<Result<IReadOnlyDictionary<string, object?>?>> ReadVersion(
        Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken);

    /// <summary>Reads a member's current record in the unit, never from a cache.</summary>
    /// <param name="domainId">The member's durable id.</param>
    /// <param name="unit">The unit of work.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The record; null when there is none. A record that holds child collections is refused: they are not read in the unit.
    /// </returns>
    Task<Result<TContract?>> ReadStored(Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken);

    /// <summary>Reads, in the unit, the record a member had when it was deleted (FDW-9987).</summary>
    /// <param name="domainId">The member's durable id.</param>
    /// <param name="unit">The unit of work.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The record; null when no deleted record has the id. A record that holds child collections is refused: a child deleted before its
    /// member was cannot be told from one deleted with it.
    /// </returns>
    Task<Result<TContract?>> ReadDeleted(Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken);

    /// <summary>Retires one version of the record, and fails when that version is no longer the current one.</summary>
    /// <param name="domain">The domain container.</param>
    /// <param name="domainKeyValues">The domain row's key values.</param>
    /// <param name="expectedVersion">The version <see cref="ReadVersion"/> answered.</param>
    /// <param name="unit">The unit of work.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when that version was retired.</returns>
    Task<Result> SupersedeVersion(
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        IReadOnlyDictionary<string, object?> expectedVersion,
        ConfigurationWriteScope unit,
        CancellationToken cancellationToken);

    /// <summary>Reads, in the unit, a member's current record with its child collections (FDW-11040).</summary>
    /// <param name="domainId">The member's durable id.</param>
    /// <param name="unit">The unit of work.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The record; null when the member has no current record; or why it could not be read.</returns>
    Task<Result<TContract?>> ReadWhole(Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken);
}
