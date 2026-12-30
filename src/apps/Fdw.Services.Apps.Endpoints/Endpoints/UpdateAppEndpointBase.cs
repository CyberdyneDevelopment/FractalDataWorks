using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Changes an app: <c>PATCH /apps/{Name}</c> (FDW-9994).</summary>
public abstract class UpdateAppEndpointBase : CrudUpdateEndpointBase<UpdateAppRequest, AppResponse>
{
    private readonly IAppConfigurationProvider _apps;

    /// <summary>Initializes a new instance of the <see cref="UpdateAppEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="apps">Reads and writes the apps.</param>
    protected UpdateAppEndpointBase(ILogger<UpdateAppEndpointBase> logger, IAppConfigurationProvider apps)
        : base(logger)
    {
        _apps = apps;
    }

    /// <inheritdoc />
    protected override string ResourceName => "apps";

    /// <inheritdoc />
    protected override string EndpointSummary => "Change an app";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Changes an app's slug, the name a person sees or the services it is made of. A member the request leaves out keeps its stored value; the services, when the request holds them, replace the whole list.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(UpdateAppRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<AppResponse?>> FindForUpdate(UpdateAppRequest request, CancellationToken ct)
    {
        var found = await _apps.Get(request.Name, ct).ConfigureAwait(false);
        return found.HasSucceeded(out var foundValue) && foundValue is not null
            ? Result<AppResponse?>.Succeeded(AppMapper.ToResponse(foundValue))
            : found.PassUp<AppResponse?>();
    }

    /// <inheritdoc />
    /// <remarks>The route can hold the app's slug, so the write is given the name on the record: the name it is given becomes the app's.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<AppResponse>> Update(UpdateAppRequest request, AppResponse existing, CancellationToken ct)
    {
        var current = (await _apps.Get(existing.Id, ct).ConfigureAwait(false))
            .WhenAbsent(() => Failure.From(AppEndpointLog<CrudUpdateEndpointBase<UpdateAppRequest, AppResponse>>.AppNotFound(Logger, existing.Name)));
        if (!current.HasSucceeded(out var currentValue))
            return current.PassUp<AppResponse>();

        var app = currentValue!;
        app.Slug = request.Slug ?? app.Slug;
        app.DisplayName = request.DisplayName ?? app.DisplayName;
        if (request.Services is { } services)
            app.Services = AppMapper.ToServices(services);

        var updated = await _apps.Update(app, AppConfigurationDomain.Name, app.Implementation, app.Name, ct).ConfigureAwait(false);
        if (!updated.IsSuccess)
            return updated.PassUp<AppResponse>();

        AppEndpointLog<CrudUpdateEndpointBase<UpdateAppRequest, AppResponse>>.AppChanged(Logger, app.Name);
        return Result<AppResponse>.Succeeded(AppMapper.ToResponse(app));
    }
}
