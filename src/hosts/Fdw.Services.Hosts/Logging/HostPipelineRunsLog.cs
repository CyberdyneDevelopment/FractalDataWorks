using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Hosts.Logging;

/// <summary>Structured events for the read of a host's PipelineRuns row when the host starts.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("FDW")]
public static partial class HostPipelineRunsLog<T>
{
    /// <summary>Logs the operational store a host's row names, whether the host carries out runs and whether it takes up queued runs.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The host, which is the row's name.</param>
    /// <param name="store">The operational store the row names.</param>
    /// <param name="hostsRuns">Whether the host carries out runs.</param>
    /// <param name="hostsQueuedRuns">Whether the host takes up queued runs.</param>
    /// <returns>The structured message for the event.</returns>
    [MessageLogging(EventId = 62160, Level = LogLevel.Information,
        Message = "Host '{host}' keeps its operational rows in '{store}'; carries out runs: {hostsRuns}; takes up queued runs: {hostsQueuedRuns}")]
    public static partial IGenericMessage RowRead(ILogger<T> logger, string host, string store, bool hostsRuns, bool hostsQueuedRuns);

    /// <summary>Logs that a host has no PipelineRuns row, which every host states.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The host, which is the name of the row that is missing.</param>
    /// <returns>The structured message for the event.</returns>
    [MessageLogging(EventId = 62161, Level = LogLevel.Error,
        Message = "Host '{host}' has no PipelineRuns row (hst.PipelineRuns '{host}'); every host states its row, with HostsRuns false for one that carries out no runs")]
    public static partial IGenericMessage RowMissing(ILogger<T> logger, string host);

    /// <summary>Logs that a host's row states no operational store, which no row may leave out.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The host, which is the row's name.</param>
    /// <returns>The structured message for the event.</returns>
    [MessageLogging(EventId = 62162, Level = LogLevel.Error,
        Message = "The PipelineRuns row of host '{host}' (hst.PipelineRuns '{host}') states no OperationalConnection; a row names the store the host's runs are kept in, and none is assumed")]
    public static partial IGenericMessage OperationalConnectionNotStated(ILogger<T> logger, string host);

    /// <summary>Logs that a service the read of the row needs is not registered when the host registers its services.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="service">The service that is missing.</param>
    /// <returns>The structured message for the event.</returns>
    [MessageLogging(EventId = 62163, Level = LogLevel.Error,
        Message = "The host's PipelineRuns row cannot be read while the host registers its services: '{service}' is not registered (the configuration gateway registers before the Host domain)")]
    public static partial IGenericMessage ReadServiceMissing(ILogger<T> logger, string service);

    /// <summary>Logs a PipelineRuns row whose implementation record is missing.</summary>
    [MessageLogging(EventId = 62164, Level = LogLevel.Error,
        Message = "The PipelineRuns row of host '{host}' (hst.PipelineRuns '{host}') has no implementation record (hst.HostPipelineRunsConfiguration), so it states no store and no run switches")]
    public static partial IGenericMessage ImplementationRowMissing(ILogger<T> logger, string host);

    /// <summary>Logs a PipelineRuns row that leaves a run switch unstated.</summary>
    [MessageLogging(EventId = 62165, Level = LogLevel.Error,
        Message = "The PipelineRuns row of host '{host}' (hst.PipelineRuns '{host}') must state HostsRuns and HostsQueuedRuns; neither is assumed")]
    public static partial IGenericMessage RunSwitchesNotStated(ILogger<T> logger, string host);
}
