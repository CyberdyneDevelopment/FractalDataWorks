using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Hosts.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Names the host that accepts a pipeline run (FDW-4084): the Id of this host's Host row, found by the host's application name through the hosts provider, as the pipeline event
/// broadcaster finds it. A host with no Host row has no identity, and the store neither accepts a run nor takes one up for it; no identity is assumed.
/// </summary>
internal static class PipelineRunHost
{
    /// <summary>Reads the Id of this host's Host row.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="services">The scope's services, which hold the hosts provider and the host environment.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The Id, or a failure naming the host and why its row could not be used.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<Guid>> IdOf<TOwner>(IServiceProvider services, ILogger<TOwner> logger, CancellationToken cancellationToken)
        => IdOf(services.GetRequiredService<IHostEnvironment>(), services.GetRequiredService<IHostConfigurationProvider>(), logger, cancellationToken);

    /// <summary>Reads the Id of this host's Host row.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="environment">The host environment.</param>
    /// <param name="hosts">The host configurations.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The Id, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<Guid>> IdOf<TOwner>(IHostEnvironment environment, IHostConfigurationProvider hosts, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var name = environment.ApplicationName;
        var host = await hosts.Get(name, cancellationToken).ConfigureAwait(false);
        if (host.IsCancelled)
        {
            return host.PassUp<Guid>();
        }

        if (!host.HasSucceeded(out var hostValue))
        {
            return host.Caused(PipelineRunRecoveryLog<TOwner>.HostRowUnavailable(logger, name, host.CurrentMessage)).PassUp<Guid>();
        }

        return hostValue is { } row && row.Id != Guid.Empty
            ? Result<Guid>.Succeeded(row.Id)
            : Failure.From(PipelineRunRecoveryLog<TOwner>.HostRowUnavailable(logger, name, "the Host row answered has no Id"));
    }
}
