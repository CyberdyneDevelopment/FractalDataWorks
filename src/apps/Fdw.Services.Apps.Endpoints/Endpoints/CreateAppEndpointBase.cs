using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Makes an app of one of the platform's app types: <c>POST /apps</c> (FDW-9994).</summary>
public abstract class CreateAppEndpointBase : CrudCreateEndpointBase<CreateAppRequest, AppResponse>
{
    private readonly IAppConfigurationProvider _apps;

    /// <summary>Initializes a new instance of the <see cref="CreateAppEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="apps">Reads and writes the apps.</param>
    protected CreateAppEndpointBase(ILogger<CreateAppEndpointBase> logger, IAppConfigurationProvider apps)
        : base(logger)
    {
        _apps = apps;
    }

    /// <inheritdoc />
    protected override string ResourceName => "apps";

    /// <inheritdoc />
    protected override string EndpointSummary => "Create an app";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Makes an app: its name, its slug, the name a person sees, its type and the services it is made of, in order. A type the platform does not have, a service the type does not offer, and a name or slug another app has are refused.";

    /// <inheritdoc />
    protected override string GetResourceName(CreateAppRequest request) => request.Name;

    /// <inheritdoc />
    /// <remarks>The write refuses a name another app has, inside its own unit of work and with its own code, so there is nothing to look up here.</remarks>
    protected override Task<IGenericResult<bool>> CheckExists(CreateAppRequest request, CancellationToken ct)
        => Task.FromResult(GenericResult<bool>.Success(false));

    /// <inheritdoc />
    protected override Task<IGenericResult> ValidateCreate(CreateAppRequest request, CancellationToken ct)
        => Task.FromResult<IGenericResult>(ReferenceEquals(AppTypes.ByName(request.AppType), AppTypes.NotFound)
            ? GenericResult.Failure(AppEndpointLog.AppTypeUnknown(Logger, request.Name, request.AppType))
            : GenericResult.Success());

    /// <inheritdoc />
    protected override async Task<IGenericResult<AppResponse>> Create(CreateAppRequest request, CancellationToken ct)
    {
        var created = await _apps.Create(
            new AppImplementationConfiguration
            {
                Domain = AppConfigurationDomain.Name,
                Implementation = request.AppType,
                Name = request.Name,
                Slug = request.Slug,
                DisplayName = request.DisplayName,
                Services = AppMapper.ToServices(request.Services),
            },
            AppConfigurationDomain.Name, request.AppType, request.Name, ct).ConfigureAwait(false);
        if (created.IsFailure)
            return created.ToNewResult<AppResponse>();

        var stored = (await _apps.Get(request.Name, ct).ConfigureAwait(false))
            .WhenAbsent(() => GenericResult<IAppImplementationConfiguration>.Failure(AppEndpointLog.AppNotFound(Logger, request.Name)));
        if (stored.IsFailure)
            return stored.ToNewResult<AppResponse>();

        AppEndpointLog.AppCreated(Logger, request.Name, request.AppType);
        return GenericResult<AppResponse>.Success(AppMapper.ToResponse(stored.Value!));
    }
}
