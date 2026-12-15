using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;

namespace Fdw.Services.Pipelines.Clients;

/// <summary>
/// The <see cref="IPipelineJobClient"/> a host is given when it asks for one by type: each request goes over the connection this host's
/// PipelineJobDispatch row names, read when the request is sent.
/// </summary>
public sealed class DefaultConnectionPipelineJobClient : IPipelineJobClient
{
    private readonly IPipelineJobClientProvider _clients;

    /// <summary>Initializes a new instance of the <see cref="DefaultConnectionPipelineJobClient"/> class.</summary>
    /// <param name="clients">Gives the client over this host's default connection.</param>
    public DefaultConnectionPipelineJobClient(IPipelineJobClientProvider clients)
    {
        _clients = clients;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<TriggerPipelineResponse>> Trigger(TriggerPipelineRequest request, CancellationToken cancellationToken = default)
    {
        var client = await _clients.GetDefault(cancellationToken).ConfigureAwait(false);
        if (client.IsFailure || client.Value is not { } job)
            return client.ToNewResult<TriggerPipelineResponse>();

        return await job.Trigger(request, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<TriggerPipelineResponse>> GetStatus(Guid executionId, CancellationToken cancellationToken = default)
    {
        var client = await _clients.GetDefault(cancellationToken).ConfigureAwait(false);
        if (client.IsFailure || client.Value is not { } job)
            return client.ToNewResult<TriggerPipelineResponse>();

        return await job.GetStatus(executionId, cancellationToken).ConfigureAwait(false);
    }
}
