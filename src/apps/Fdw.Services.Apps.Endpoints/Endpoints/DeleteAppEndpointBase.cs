using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Deletes an app: <c>DELETE /apps/{Name}</c> (FDW-9994).</summary>
/// <remarks>The services the app is made of are not touched.</remarks>
public abstract class DeleteAppEndpointBase : CrudDeleteEndpointBase<AppNameRequest>
{
    private readonly IAppConfigurationProvider _apps;

    /// <summary>Initializes a new instance of the <see cref="DeleteAppEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="apps">Reads and writes the apps.</param>
    protected DeleteAppEndpointBase(ILogger<DeleteAppEndpointBase> logger, IAppConfigurationProvider apps)
        : base(logger)
    {
        _apps = apps;
    }

    /// <inheritdoc />
    protected override string ResourceName => "apps";

    /// <inheritdoc />
    protected override string EndpointSummary => "Delete an app";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Deletes an app, found by its name or its slug. The services it is made of, and what they hold, stay.";

    /// <inheritdoc />
    protected override string DeletePolicy => "apps:write";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(AppNameRequest request) => request.Name;

    /// <inheritdoc />
    protected override async Task<IGenericResult<bool>> CheckExistsForDelete(AppNameRequest request, CancellationToken ct)
    {
        var found = await _apps.Get(request.Name, ct).ConfigureAwait(false);
        return found.IsFailure ? found.ToNewResult<bool>() : GenericResult<bool>.Success(found.Value is not null);
    }

    /// <inheritdoc />
    /// <remarks>The route can hold the app's slug, so the app is read and deleted by its id.</remarks>
    protected override async Task<IGenericResult> Delete(AppNameRequest request, CancellationToken ct)
    {
        var found = (await _apps.Get(request.Name, ct).ConfigureAwait(false))
            .WhenAbsent(() => GenericResult<IAppImplementationConfiguration>.Failure(AppEndpointLog.AppNotFound(Logger, request.Name)));
        if (found.IsFailure)
            return found;

        var deleted = await _apps.Delete(found.Value!.Id, ct).ConfigureAwait(false);
        if (deleted.IsSuccess)
            AppEndpointLog.AppDeleted(Logger, found.Value.Name);

        return deleted;
    }
}
