using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Reads one app by its name or its slug: <c>GET /apps/{Name}</c> (FDW-9994).</summary>
/// <remarks>An app the caller cannot see answers as one that is not there.</remarks>
public abstract class GetAppEndpointBase : CrudGetEndpointBase<AppNameRequest, AppResponse>
{
    private readonly IAppConfigurationProvider _apps;

    /// <summary>Initializes a new instance of the <see cref="GetAppEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="apps">Reads and writes the apps.</param>
    protected GetAppEndpointBase(ILogger<GetAppEndpointBase> logger, IAppConfigurationProvider apps)
        : base(logger)
    {
        _apps = apps;
    }

    /// <inheritdoc />
    protected override string ResourceName => "apps";

    /// <inheritdoc />
    protected override string EndpointSummary => "Get an app";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns one app, found by its name or its slug, with its type and its services in order.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(AppNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<AppResponse?>> FindByIdentifier(AppNameRequest request, CancellationToken ct)
    {
        var found = await _apps.Get(request.Name, ct).ConfigureAwait(false);
        return found.HasSucceeded(out var foundValue) && foundValue is not null
            ? Result<AppResponse?>.Succeeded(AppMapper.ToResponse(foundValue))
            : found.PassUp<AppResponse?>();
    }
}
