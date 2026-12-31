using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Endpoints.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Lists the apps the caller can see, one page at a time in name order: <c>GET /apps</c> (FDW-9994).</summary>
public abstract class ListAppsEndpointBase : CrudPageEndpointBase<IAppImplementationConfiguration, AppResponse>
{
    private readonly IAppConfigurationProvider _apps;

    /// <summary>Initializes a new instance of the <see cref="ListAppsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="apps">Reads and writes the apps.</param>
    protected ListAppsEndpointBase(ILogger<ListAppsEndpointBase> logger, IAppConfigurationProvider apps)
        : base(logger)
    {
        _apps = apps;
    }

    /// <inheritdoc />
    protected override string ResourceName => "apps";

    /// <inheritdoc />
    protected override string EndpointSummary => "List the apps";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of the apps the caller can see, in name order, sized by ?skip= and ?take=, each with its type and its services in order. ?q= finds text in the name, as ?match= says; ?id= keeps those ids; ?total=true adds how many apps the selections keep in all.";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ConfigurationPage<IAppImplementationConfiguration>>> LoadPage(PaginatedListRequest paging, CancellationToken ct)
    {
        AppEndpointLog<CrudPageEndpointBase<IAppImplementationConfiguration, AppResponse>>.ListingApps(Logger, paging.Skip, paging.Take);
        return _apps.Get(
            new DomainQuery(Search.IdFilter(nameof(DomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, ct);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<AppResponse>> ToSummary(IAppImplementationConfiguration item, CancellationToken ct)
        => Task.FromResult(Result<AppResponse>.Succeeded(AppMapper.ToResponse(item)));
}
