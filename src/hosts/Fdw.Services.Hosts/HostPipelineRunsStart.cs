using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Hosts.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Hosts;

/// <summary>
/// Reads a host's PipelineRuns row when the host starts: the operational store it names and whether the host takes up queued runs.
/// </summary>
/// <remarks>
/// The row is named for the host (its application name, as its Host row is). It is read while the host registers its services, because the pipeline
/// registrations decide from it which background services the host runs, and that is decided before the container is built. Every host has a row: a host
/// that carries out no runs states that in it. A missing row, a row with no implementation record, a row that names no store or leaves a run switch
/// unstated, and a read that fails each stop the host.
/// </remarks>
public static class HostPipelineRunsStart
{
    /// <summary>Reads the host's row through the PipelineRuns domain provider.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="provider">The PipelineRuns domain provider.</param>
    /// <param name="hostName">The host's name, which is the name of its row.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The host's pipeline runs, or the failure of the read or of the row.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IHostPipelineRuns>> Read<TOwner>(
        IPipelineRunsConfigurationProvider provider,
        string hostName,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var row = await provider.Get(hostName, cancellationToken).ConfigureAwait(false);
        if (!row.HasSucceeded(out var rowValue))
        {
            return row.PassUp<IHostPipelineRuns>();
        }

        if (rowValue is not { } configured)
        {
            // Why asked again: the read answers nothing both for a host with no row and for a row with no implementation record, and each failure says which.
            var present = await provider.HasRow(hostName, cancellationToken).ConfigureAwait(false);
            if (!present.HasSucceeded(out var presentValue))
            {
                return present.PassUp<IHostPipelineRuns>();
            }

            return Failure.From(presentValue
                ? HostPipelineRunsLog<TOwner>.ImplementationRowMissing(logger, hostName)
                : HostPipelineRunsLog<TOwner>.RowMissing(logger, hostName));
        }

        if (string.IsNullOrWhiteSpace(configured.OperationalConnection))
        {
            return Failure.From(HostPipelineRunsLog<TOwner>.OperationalConnectionNotStated(logger, hostName));
        }

        if (configured.HostsRuns is not { } hostsRuns || configured.HostsQueuedRuns is not { } hostsQueuedRuns)
        {
            return Failure.From(HostPipelineRunsLog<TOwner>.RunSwitchesNotStated(logger, hostName));
        }

        var runs = new HostPipelineRuns(hostName, configured.OperationalConnection.Trim(), hostsRuns, hostsQueuedRuns);
        HostPipelineRunsLog<TOwner>.RowRead(logger, hostName, runs.OperationalConnection!, runs.HostsAtOnceRuns, runs.HostsQueuedRuns);
        return Result<IHostPipelineRuns>.Succeeded(runs);
    }

    /// <summary>
    /// Reads the host's row from the registrations made so far, in the platform's scope, as the data gateway domain reads its own row while it registers.
    /// </summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">Optional logger factory for startup diagnostics.</param>
    /// <returns>The host's pipeline runs, or the failure that stops the host.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Result<IHostPipelineRuns> ReadAtRegistration(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory)
    {
        var logger = loggerFactory?.CreateLogger(typeof(HostPipelineRunsStart)).ForOwner<HostPipelineRuns>() ?? NullLogger<HostPipelineRuns>.Instance;
        using var built = builder.Services.BuildServiceProvider();

        if (built.GetService<IConfigurationGatewayProvider>() is null)
        {
            return Failure.From(HostPipelineRunsLog<HostPipelineRuns>.ReadServiceMissing(logger, nameof(IConfigurationGatewayProvider)));
        }

        if (built.GetService<IAuthenticationContextAccessor>() is not { } authentication)
        {
            return Failure.From(HostPipelineRunsLog<HostPipelineRuns>.ReadServiceMissing(logger, nameof(IAuthenticationContextAccessor)));
        }

        var provider = built.GetRequiredService<IPipelineRunsConfigurationProvider>();
        using (new SystemAuthenticationContextScope(authentication))
        {
#pragma warning disable VSTHRD002
            return Read(provider, builder.Environment.ApplicationName, logger).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        }
    }
}
