using System.Threading;
using System.Threading.Tasks;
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
    /// <param name="provider">The PipelineRuns domain provider.</param>
    /// <param name="hostName">The host's name, which is the name of its row.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The host's pipeline runs, or the failure of the read or of the row.</returns>
    public static async Task<IGenericResult<IHostPipelineRuns>> Read(
        IPipelineRunsConfigurationProvider provider,
        string hostName,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var row = await provider.Get(hostName, cancellationToken).ConfigureAwait(false);
        if (row.IsFailure)
        {
            return row.ToNewResult<IHostPipelineRuns>();
        }

        if (row.Value is not { } configured)
        {
            // Why asked again: the read answers nothing both for a host with no row and for a row with no implementation record, and each failure says which.
            var present = await provider.HasRow(hostName, cancellationToken).ConfigureAwait(false);
            if (present.IsFailure)
            {
                return present.ToNewResult<IHostPipelineRuns>();
            }

            return GenericResult<IHostPipelineRuns>.Failure(present.Value
                ? HostPipelineRunsLog.ImplementationRowMissing(logger, hostName)
                : HostPipelineRunsLog.RowMissing(logger, hostName));
        }

        if (string.IsNullOrWhiteSpace(configured.OperationalConnection))
        {
            return GenericResult<IHostPipelineRuns>.Failure(HostPipelineRunsLog.OperationalConnectionNotStated(logger, hostName));
        }

        if (configured.HostsRuns is not { } hostsRuns || configured.HostsQueuedRuns is not { } hostsQueuedRuns)
        {
            return GenericResult<IHostPipelineRuns>.Failure(HostPipelineRunsLog.RunSwitchesNotStated(logger, hostName));
        }

        var runs = new HostPipelineRuns(hostName, configured.OperationalConnection.Trim(), hostsRuns, hostsQueuedRuns);
        HostPipelineRunsLog.RowRead(logger, hostName, runs.OperationalConnection!, runs.HostsAtOnceRuns, runs.HostsQueuedRuns);
        return GenericResult<IHostPipelineRuns>.Success(runs);
    }

    /// <summary>
    /// Reads the host's row from the registrations made so far, in the platform's scope, as the data gateway domain reads its own row while it registers.
    /// </summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">Optional logger factory for startup diagnostics.</param>
    /// <returns>The host's pipeline runs, or the failure that stops the host.</returns>
    internal static IGenericResult<IHostPipelineRuns> ReadAtRegistration(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory)
    {
        ILogger logger = loggerFactory?.CreateLogger(typeof(HostPipelineRunsStart)) ?? NullLogger.Instance;
        using var built = builder.Services.BuildServiceProvider();

        if (built.GetService<IConfigurationGatewayProvider>() is null)
        {
            return GenericResult<IHostPipelineRuns>.Failure(HostPipelineRunsLog.ReadServiceMissing(logger, nameof(IConfigurationGatewayProvider)));
        }

        if (built.GetService<IAuthenticationContextAccessor>() is not { } authentication)
        {
            return GenericResult<IHostPipelineRuns>.Failure(HostPipelineRunsLog.ReadServiceMissing(logger, nameof(IAuthenticationContextAccessor)));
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
