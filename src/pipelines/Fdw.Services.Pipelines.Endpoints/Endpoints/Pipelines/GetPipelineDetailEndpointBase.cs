using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.Transformations.Configuration;
using Fdw.Services.Etl;
using Fdw.Services.Etl.Transforms;
using Fdw.Web.RestEndpoints.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Endpoint to get detailed pipeline configuration by name or id.
/// </summary>
public abstract class GetPipelineDetailEndpointBase : Endpoint<GetPipelineRequest, PipelineDetailResponse>
{
    private readonly IPipelineConfigurationProvider _pipelineProvider;

    /// <summary>Initializes a new instance of the <see cref="GetPipelineDetailEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="pipelineProvider">Reads the pipeline.</param>
    protected GetPipelineDetailEndpointBase(
        ILogger<GetPipelineDetailEndpointBase> logger,
        IPipelineConfigurationProvider pipelineProvider)
    {
        EndpointLogger = logger;
        _pipelineProvider = pipelineProvider;
    }


    /// <summary>Gets the logger instance. Resolved during HandleAsync.</summary>
    protected ILogger<GetPipelineDetailEndpointBase> EndpointLogger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        // A read of one record is a POST, its name in the body: a GET is a plain paged list and nothing else (FDW-978).
        Post("/pipelines/get");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get pipeline configuration by name";
            s.Description = "Returns detailed configuration for a specific pipeline. Requires Admin or Operator role.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(GetPipelineRequest req, CancellationToken ct)
    {
        // Exactly one of id and name: both would leave which one wins to chance, neither names nothing.
        var byName = !string.IsNullOrWhiteSpace(req.Name);
        if (byName == req.Id.HasValue)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(PipelinesAnswerLog<GetPipelineDetailEndpointBase>.GetPipelineDetailNameExactlyOneOfId(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var asked = byName ? req.Name! : req.Id!.Value.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
        OnFetchingPipeline(asked);

        var result = byName
            ? await _pipelineProvider.Get(req.Name!, ct).ConfigureAwait(false)
            : await _pipelineProvider.Get(req.Id!.Value, ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
        {
            OnPipelineFetchFailed(asked, result.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        var pipeline = resultValue;
        if (pipeline is null)
        {
            OnPipelineNotFound(asked);
            await HttpContext.WriteNotFound("Pipeline", asked, ct).ConfigureAwait(false);
            return;
        }

        if (string.IsNullOrEmpty(pipeline.Implementation))
        {
            OnPipelineFetchFailed(asked, $"Pipeline '{asked}' has no kind (Implementation).");
            await Send.ResultAsync(TypedResults.Json(new { Error = "Invalid pipeline", Details = $"Pipeline '{asked}' has no kind (Implementation)." }, statusCode: 500)).ConfigureAwait(false);
            return;
        }

        OnPipelineRetrieved(asked);

        await Send.OkAsync(PipelineDetailMapper.Map(pipeline), ct).ConfigureAwait(false);
    }

    /// <summary>Called when fetching pipeline. Override for custom logging.</summary>
    protected virtual void OnFetchingPipeline(string name) { }

    /// <summary>Called when pipeline fetch fails. Override for custom logging.</summary>
    protected virtual void OnPipelineFetchFailed(string name, string? error) { }

    /// <summary>Called when pipeline is not found. Override for custom logging.</summary>
    protected virtual void OnPipelineNotFound(string name) { }

    /// <summary>Called when pipeline is retrieved. Override for custom logging.</summary>
    protected virtual void OnPipelineRetrieved(string name) { }
}
