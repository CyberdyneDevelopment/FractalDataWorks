using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tags;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Services.Abstractions;
using Fdw.Web.RestEndpoints.Models;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Base endpoint for listing configured connections, one page at a time (FDW-951).
/// </summary>
/// <remarks>
/// Each connection is read as a record only; nothing in the summary hangs from it, so no description is read either. The disabled states of the page's connections
/// are read together, once (FDW-4290). <c>?q=</c> finds a connection by its name and its description, in the one query that reads the page (FDW-8146).
/// </remarks>
public abstract class ListConnectionsEndpointBase
    : CrudPageEndpointBase<ConnectionListing, ConnectionSummaryDto>
{
    private readonly IDomainMemberPageProvider<IConnectionImplementationConfiguration> _connections;
    private readonly IConnectionDisabledStates _states;
    private readonly ITagService? _tags;

    /// <summary>Initializes a new instance of the <see cref="ListConnectionsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="connections">Reads the page of connections a query on the connection table chooses.</param>
    /// <param name="states">Where the disabled state of a connection is kept; the page's states are read with one read (FDW-4290).</param>
    /// <param name="tags">The Tags service that answers <c>?tag=</c>; absent on a host that does not run it, which then refuses a request that sends <c>tag</c> (FDW-3816).</param>
    protected ListConnectionsEndpointBase(
        ILogger<ListConnectionsEndpointBase> logger,
        IDomainMemberPageProvider<IConnectionImplementationConfiguration> connections,
        IConnectionDisabledStates states,
        ITagService? tags = null) : base(logger)
    {
        _connections = connections;
        _states = states;
        _tags = tags;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "connections";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override bool Scoped => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of connections in name order, sized by ?skip= and ?take=. ?q= finds text in the name and in the description, as ?match= says and as far as " +
        "the DescriptionSearchReach setting reaches; ?id= keeps those ids; ?tag= keeps the connections that carry every tag named; ?organizationId= keeps the connections of one " +
        "organization; ?app= keeps the connections in one app, by its name or slug; ?workspace= keeps the connections in one workspace, by its name; ?total=true adds how many connections the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    /// <remarks>
    /// <c>?tag=</c> keeps the connections that carry every tag named (FDW-3816), as a condition of the one query that pages the list (FDW-8294). The list shows
    /// no description, so it reads none.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<ConnectionListing>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        var selection = await TagSelection.Read(TaggedWith, _tags, "Connection", Logger, ct).ConfigureAwait(false);
        if (!selection.HasSucceeded(out var selectionValue) || selectionValue is null)
            return selection.PassUp<ConfigurationPage<ConnectionListing>>();

        // The tag selection is a condition of the one query, so only the page's connections are composed (FDW-8294); a tagged list carries its total.
        var tagged = selectionValue;
        var kept = await Scope.Narrow(
            tagged.Narrow(Search.IdFilter(nameof(DomainConfiguration.Id)), nameof(DomainConfiguration.Id)), "Connection", HttpContext.RequestServices, ct).ConfigureAwait(false);
        if (!kept.HasSucceeded(out var keptValue))
            return kept.PassUp<ConfigurationPage<ConnectionListing>>();

        var page = await _connections.Get(
            new DomainQuery(
                keptValue,
                null, paging.Skip, paging.Take, Search.IncludeTotal || tagged.Applies, Search.Search),
            ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is null)
            return page.PassUp<ConfigurationPage<ConnectionListing>>();

        var read = pageValue;
        return Result<ConfigurationPage<ConnectionListing>>.Succeeded(new ConfigurationPage<ConnectionListing>(read.Skip, read.Take, read.HasMore, fail => Listings(read, fail, ct), read.Total));
    }

    // The page holds at most Take records, so they are read first and their states are asked for together; a page whose records or states
    // cannot be read ends with that failure and no row is shown as enabled for want of an answer (FDW-4290).
    private async IAsyncEnumerable<ConnectionListing> Listings(
        ConfigurationPage<IConnectionImplementationConfiguration> page,
        Action<Result> fail,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var connections = new List<IConnectionImplementationConfiguration>();
        await foreach (var connection in page.Items.WithCancellation(ct).ConfigureAwait(false))
            connections.Add(connection);

        if (!page.Outcome.IsSuccess)
        {
            fail(page.Outcome);
            yield break;
        }

        var states = await _states.ReadMany([.. connections.Select(connection => connection.Id)], ct).ConfigureAwait(false);
        if (!states.HasSucceeded(out var statesValue) || statesValue is null)
        {
            fail(states.PassUp());
            yield break;
        }

        foreach (var connection in connections)
            yield return new ConnectionListing(connection, statesValue.TryGetValue(connection.Id, out var disabled) ? disabled : null);
    }

    /// <summary>Leaves out connections with no name or implementation, and rows naming the domain as their implementation.</summary>
    /// <param name="item">The connection.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True to list the connection.</returns>
    protected override ValueTask<bool> Include(ConnectionListing item, CancellationToken ct)
        => ValueTask.FromResult(!string.IsNullOrWhiteSpace(item.Connection.Name)
            && !string.IsNullOrWhiteSpace(item.Connection.Implementation)
            && !string.Equals(item.Connection.Implementation, "Connection", StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ConnectionSummaryDto>> ToSummary(ConnectionListing item, CancellationToken ct)
    {
        var summary = MapToSummary(item.Connection);
        summary.Disabled = item.Disabled is { } disabled ? ConnectionDisabledDto.Of(disabled) : null;
        return Task.FromResult(Result<ConnectionSummaryDto>.Succeeded(summary));
    }

    /// <summary>Maps a connection to its summary.</summary>
    /// <param name="config">The connection.</param>
    /// <returns>The summary.</returns>
    protected virtual ConnectionSummaryDto MapToSummary(IConnectionImplementationConfiguration config)
    {
        return new ConnectionSummaryDto
        {
            Id = config.Id,
            Name = config.Name,
            ConnectionType = config.Implementation,
            OrganizationId = config.OrganizationId,
            SchemaDiscovery = SchemaDiscoveryTypeInfo.Of(config.SchemaDiscovery),
        };
    }
}
