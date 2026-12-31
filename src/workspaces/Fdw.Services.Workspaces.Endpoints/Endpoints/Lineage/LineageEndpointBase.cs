using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The shared part of the lineage endpoints: they read through the map's providers and access rules, and refuse as the map does.</summary>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The response type.</typeparam>
public abstract class LineageEndpointBase<TRequest, TResponse> : Endpoint<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : notnull
{
    private readonly MapSources _sources;
    private readonly MapScopeSelector _scopes;
    private readonly IFrameworkAuthorizationService _authorization;
    private LineageReader? _reader;

    private protected LineageEndpointBase(
        ILogger<LineageEndpointBase<TRequest, TResponse>> logger,
        IDataSetConfigurationProvider dataSets,
        IDataStoreConfigurationProvider dataStores,
        PipelineServiceConfigurationProvider pipelines,
        IDataSetVariationConfigurationProvider variations,
        ICategoryConfigurationProvider categories,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IFrameworkAuthorizationService authorization)
    {
        LineageLogger = logger ?? NullLogger<LineageEndpointBase<TRequest, TResponse>>.Instance;
        _sources = new MapSources(dataSets, dataStores, pipelines, pipelines, variations, categories);
        _scopes = new MapScopeSelector(workspaces, access, LineageLogger.ForOwner<MapScopeSelector>());
        _authorization = authorization;
    }

    private protected ILogger<LineageEndpointBase<TRequest, TResponse>> LineageLogger { get; }

    // Made on first use, inside the request: the gateway that keeps the members is resolved from it.
    private protected LineageReader Reader
        => _reader ??= new LineageReader(_sources.KeptBy(Resolve<IConfigurationGatewayProvider>()), _scopes, _authorization, LineageLogger.ForOwner<LineageReader>());

    private protected void ConfigureLineage(string route, string summary, string description)
    {
        Get(route);
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:read");
#endif
        Summary(s =>
        {
            s.Summary = summary;
            s.Description = description;
        });
        Description(x => x.WithTags("lineage"));
    }

    private protected async Task Reply(Result<TResponse> result, CancellationToken ct)
    {
        if (!result.HasSucceeded(out var resultValue))
        {
            await Send.ResultAsync(MapProblemDetails.From(result.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(resultValue!, ct).ConfigureAwait(false);
    }
}
