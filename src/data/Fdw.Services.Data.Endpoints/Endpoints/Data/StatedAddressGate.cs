using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Decides whether a data store or data set may be saved with an absolute address in a path, a container name or an endpoint, by whether the connection it
/// is reached through and the platform administrator's list allow that address (FDW-9244).
/// </summary>
/// <remarks>
/// A path, container name or endpoint is normally relative, and is joined to the connection's own address. An absolute http or https address in one
/// replaces the connection's address in the request, so the request would carry the connection's credentials to another host. The request is refused where it is
/// sent (the same refusal, <c>RequestLeavesConnectionAddress</c>); this refuses it at the save, so the row is never stored. A row stored before this is refused at
/// use and never rewritten. An address on the connection's own origin is accepted when the list allows it.
/// </remarks>
public static class StatedAddressGate
{
    /// <summary>Admits or refuses saving <paramref name="stated"/> on the store or set that is reached through <paramref name="connectionId"/>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="connections">Reads the connection.</param>
    /// <param name="connectionId">The connection the store is reached through; null for an abstract store, which calls no address.</param>
    /// <param name="ownerName">The data store the addresses belong to, named when its connection cannot be read.</param>
    /// <param name="stated">The paths, container names and endpoints the caller stated; those that are not an absolute http or https address are not judged here.</param>
    /// <param name="policy">Gets the platform administrator's list of allowed addresses; asked only when an address is stated.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Ends the reads.</param>
    /// <returns>
    /// Success when none is an absolute address or every one is on the connection's own origin and listed; <c>RequestLeavesConnectionAddress</c> for one on
    /// another host; <c>OutboundAddressNotAllowed</c> for one the list does not allow.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Admit<TOwner>(
        IConnectionConfigurationProvider connections,
        Guid? connectionId,
        string ownerName,
        IEnumerable<string?> stated,
        Func<IOutboundAddressPolicy> policy,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var addresses = stated.Select(Absolute).OfType<Uri>().ToList();
        if (addresses.Count == 0 || connectionId is not { } id)
            return Result.Succeeded();

        var connection = await connections.Get(id, cancellationToken).ConfigureAwait(false);
        if (connection.IsFailure || connection.IsCancelled)
            return connection.WithoutValue();
        if (!connection.HasSucceeded(out var connectionValue) || connectionValue is not { } found)
            return Failure.From(DataStoreEndpointLog<TOwner>.ConnectionNameUnresolved(logger, id, ownerName));

        var called = ConnectionTypes.ByName(found.Implementation).AddressesCalled(found, logger);
        if (called.IsFailure || called.IsCancelled)
            return called.WithoutValue();

        // A connection that calls no address (a database, a folder) has nothing an absolute address could replace.
        if (!called.HasSucceeded(out var calledValue) || calledValue is not { Count: > 0 } own)
            return Result.Succeeded();

        var list = policy();
        foreach (var address in addresses)
        {
            var checks = own.Select(connectionAddress => list.CheckBound(connectionAddress, address)).ToList();
            if (!checks.Any(check => check.IsSuccess))
                return checks[0];

            var allowed = await list.Check(address, cancellationToken).ConfigureAwait(false);
            if (!allowed.IsSuccess)
                return allowed;
        }

        return Result.Succeeded();
    }

    /// <summary>Admits or refuses saving a data set whose sources state <paramref name="sources"/>' paths, container names and endpoints.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="stores">Reads the data store each source is read from, whose connection the addresses are judged against.</param>
    /// <param name="connections">Gets the reader of connections; asked only when an address is stated.</param>
    /// <param name="sources">The sources the request states.</param>
    /// <param name="policy">Gets the platform administrator's list of allowed addresses; asked only when an address is stated.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Ends the reads.</param>
    /// <returns>Success, or the first refusal of <see cref="Admit"/>; a source whose store cannot be found is left to the checks that name it.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> AdmitSources<TOwner>(
        IDataStoreConfigurationProvider stores,
        Func<IConnectionConfigurationProvider> connections,
        IEnumerable<CreateDataSetSourceRequest> sources,
        Func<IOutboundAddressPolicy> policy,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        foreach (var source in sources.Where(source => !string.IsNullOrWhiteSpace(source.DataStoreName)))
        {
            string?[] stated = [source.PathValue, source.ContainerName, source.HttpEndpoint];
            if (stated.All(value => Absolute(value) is null))
                continue;

            var store = await stores.Get(source.DataStoreName!, cancellationToken).ConfigureAwait(false);
            if (store.IsFailure || store.IsCancelled)
                return store.WithoutValue();
            if (!store.HasSucceeded(out var storeValue) || storeValue is not { } found)
                continue;

            var admitted = await Admit(connections(), found.ConnectionId, found.Name, stated, policy, logger, cancellationToken).ConfigureAwait(false);
            if (!admitted.IsSuccess)
                return admitted;
        }

        return Result.Succeeded();
    }

    // The address a value states when it is an absolute http or https address; null for a relative path, a file path or a name.
    private static Uri? Absolute(string? value)
        => value is not null
            && Uri.TryCreate(value, UriKind.Absolute, out var address)
            && (string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            ? address
            : null;
}
