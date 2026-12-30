using Fdw.Services.Identity;
using Fdw.Services.Identity.Abstractions;
﻿using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity.Endpoints;

/// <summary>
/// Lists the managed identities configured in this deployment.
/// </summary>
/// <remarks>
/// Returns no credential and no token — see <see cref="IdentitySummaryResponse"/>. A page is one read of the
/// identities domain table: a summary is the identity's id, its name and its mechanism (the domain row's
/// implementation), so no identity is composed to list it (FDW-1006). It streams the page envelope
/// <c>{skip, take, hasMore, items}</c> every domain list uses; it used to compose every identity and answer an
/// in-memory <c>PaginatedResponse</c> (items and totalCount).
/// </remarks>
public abstract class ListIdentitiesEndpointBase : CrudPageEndpointBase<DomainConfiguration, IdentitySummaryResponse>
{
    /// <summary>Initializes a new instance of the <see cref="ListIdentitiesEndpointBase"/> class.</summary>
    protected ListIdentitiesEndpointBase(ILogger<ListIdentitiesEndpointBase> logger) : base(logger)
    {
    }

    /// <summary>Gets the configuration provider a page of identities is read through.</summary>
    protected abstract IIdentityServiceConfigurationProvider Identities { get; }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "identities";

    /// <summary>Gets the authorization policy for read access.</summary>
    protected override string ReadPolicy => "identities:read";

    /// <summary>Gets the OpenAPI summary for this endpoint.</summary>
    protected override string EndpointSummary => "List configured managed identities";

    /// <summary>Gets the OpenAPI description for this endpoint.</summary>
    protected override string EndpointDescription =>
        "Streams one page of the configured managed identities in name order. Never returns credentials or tokens. ?q= finds text in the name and the " +
        "description, which the list does not show, as far as the DescriptionSearchReach setting reaches; ?match= says how the text is compared; ?id= keeps those ids; ?total=true adds how many the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <summary>Reads one page of identities from the identities domain table, held to the tenants the caller reaches.</summary>
    /// <param name="paging">The page the caller asked for.</param>
    /// <param name="ct">Propagated cancellation token.</param>
    /// <returns>The page, or a structured failure when its rows could not be read or the caller reaches no tenant's identities.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<DomainConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        var reach = await IdentityReach.Of(HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<ConfigurationPage<DomainConfiguration>>();

        return await Identities.Get(
            reachValue!.Reached(new DomainQuery(Search.IdFilter(nameof(DomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search)),
            ct).ConfigureAwait(false);
    }

    /// <summary>Produces the summary written for one identity.</summary>
    /// <param name="item">The identity, as the identities domain table holds it.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The summary.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<IdentitySummaryResponse>> ToSummary(DomainConfiguration item, CancellationToken ct)
        => Task.FromResult(Result<IdentitySummaryResponse>.Succeeded(MapToSummary(item)));

    /// <summary>Maps a domain row to its summary view.</summary>
    /// <param name="configuration">The identity's domain row.</param>
    /// <returns>The summary.</returns>
    protected virtual IdentitySummaryResponse MapToSummary(DomainConfiguration configuration)
        => new()
        {
            Id = configuration.Id,
            Name = configuration.Name,
            Mechanism = configuration.Implementation,
        };
}
