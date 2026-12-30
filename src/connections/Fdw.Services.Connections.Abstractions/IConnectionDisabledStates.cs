using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// Whether a connection is disabled, and the way to disable and enable one (FDW-3951).
/// </summary>
/// <remarks>
/// A disabled connection is refused wherever it is resolved, with the coded failure ConnectionDisabled. The state is
/// kept apart from the connection's definition: an evaluation firing on the ETL host records it without saving the
/// connection, so it cannot race a person's edit, and an ordinary save of the connection cannot write a stale state back.
/// Every change is a new version of the state, so the history of disabling and enabling is kept.
/// </remarks>
public interface IConnectionDisabledStates
{
    /// <summary>
    /// Reads the state of one connection for the caller: from the store, or from a read of the same caller a few seconds old that no change
    /// to the state on this host has dropped since.
    /// </summary>
    /// <param name="connectionId">The Id of the connection's domain row.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The record when the connection is disabled, or a successful result carrying nothing when it is not.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<ConnectionDisabledRecord?>> Read(Guid connectionId, CancellationToken cancellationToken = default);

    /// <summary>Reads the states of many connections with one read of the store, from the store and not from a cache (FDW-4290).</summary>
    /// <param name="connectionIds">The Ids of the connections' domain rows.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The records of the connections that are disabled, by connection Id; a connection that is not disabled has no entry. An empty set of Ids reads nothing and answers an empty result.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IReadOnlyDictionary<Guid, ConnectionDisabledRecord>>> ReadMany(IReadOnlyCollection<Guid> connectionIds, CancellationToken cancellationToken = default);

    /// <summary>Disables a connection and records why. The state is stamped with the connection's own tenant, read from its row, so that tenant's reads see it.</summary>
    /// <param name="connectionId">The Id of the connection's domain row.</param>
    /// <param name="requestingTenantId">The tenant on whose behalf the connection is disabled (the tenant of the evaluation that fired).</param>
    /// <param name="requesterMayDisableOtherTenants">Whether the requesting tenant may disable a connection another tenant owns (a global-tenant rule, when the platform allows it). When it may not, only the connection's own tenant may disable it.</param>
    /// <param name="reason">Why the connection is disabled. Required.</param>
    /// <param name="disabledBy">Who or what disables it. Required.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The record of the disabled connection. A connection that is already disabled is left as it is and its record is
    /// returned: the first reason stands. A connection with no row the reader can see is a failure, and so is one another tenant owns: that is refused with a Forbidden failure and nothing is written.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<ConnectionDisabledRecord>> Disable(
        Guid connectionId, Guid requestingTenantId, bool requesterMayDisableOtherTenants, string reason, string disabledBy, CancellationToken cancellationToken = default);

    /// <summary>Enables a connection again and records why.</summary>
    /// <param name="connectionId">The Id of the connection's domain row.</param>
    /// <param name="reason">Why it is enabled again. Required.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; also when the connection was not disabled, which leaves it as it is.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> Enable(Guid connectionId, string reason, CancellationToken cancellationToken = default);
}
