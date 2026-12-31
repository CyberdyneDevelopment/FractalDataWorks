using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Base endpoint for proxying ETL job trigger requests.
/// </summary>
public abstract class TriggerEtlJobProxyEndpointBase : Endpoint<ProxyTriggerEtlRequest, TriggerPipelineResponse>
{
    /// <summary>Initializes a new instance of the <see cref="TriggerEtlJobProxyEndpointBase"/> class.</summary>
        private readonly IPipelineJobClient _client;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<TriggerEtlJobProxyEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="TriggerEtlJobProxyEndpointBase"/> class.</summary>
    protected TriggerEtlJobProxyEndpointBase(ILogger<TriggerEtlJobProxyEndpointBase> logger, IPipelineJobClient client)
    {
        EndpointLogger = logger;
        _client = client;
    }


    /// <inheritdoc />
    public override void Configure()
    {
        Post("/etl/trigger");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:execute");
#endif
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (summary, tags, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(ProxyTriggerEtlRequest req, CancellationToken ct)
    {
        
        ProxyEndpointLog<TriggerEtlJobProxyEndpointBase>.ProxyRequest(EndpointLogger, "POST", "Etl", "etl/trigger");

        var request = new TriggerPipelineRequest
        {
            Name = req.PipelineName,
            TriggerSource = req.TriggerSource,
            Parameters = req.Parameters,
            RunRoles = req.RunRoles,
            TestRowsPerSource = req.TestRowsPerSource,
        };

        var result = await _client.Trigger(request, ct).ConfigureAwait(false);

        if (result.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!result.HasSucceeded(out var resultValue))
        {
            var errorMessage = result.FailureReason().Message;
            ProxyEndpointLog<TriggerEtlJobProxyEndpointBase>.ProxyFailed(EndpointLogger, "Etl", errorMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result.Caused(ProxyEndpointLog<TriggerEtlJobProxyEndpointBase>.TriggerEtlJobProxyFailedToProxyRequestTo(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        ProxyEndpointLog<TriggerEtlJobProxyEndpointBase>.ProxyResponse(EndpointLogger, "Etl", 202);
        await Send.ResponseAsync(resultValue!, 202, ct).ConfigureAwait(false);
    }
}
