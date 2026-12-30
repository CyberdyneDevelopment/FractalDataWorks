using Fdw.Configuration;

namespace Fdw.Services.Hosts.Abstractions;

/// <summary>
/// The contract every PipelineRuns implementation's configuration satisfies: where a host keeps its runs and which runs it carries out.
/// </summary>
public interface IPipelineRunsImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets the name of the operational store this host's runs, run requests, audit, execution and quality rows live in.</summary>
    /// <remarks>
    /// A data store declared in the platform configuration (OpsDb in the reference hosts). Required: a row that states none is refused when the host starts.
    /// </remarks>
    string OperationalConnection { get; }

    /// <summary>Gets a value indicating whether this host carries out pipeline runs.</summary>
    /// <remarks>
    /// True for a host that starts, answers and carries out runs (the ETL host, an API serving a hub's chat turns). False for a host that keeps rows in the
    /// operational store without running pipelines (an API that serves the run history, quality and audit routes only): it registers none of the services
    /// that carry out runs, and is asked for no runner. Required: a row that leaves it unstated is refused when the host starts.
    /// </remarks>
    bool? HostsRuns { get; }

    /// <summary>Gets a value indicating whether this host takes up queued runs.</summary>
    /// <remarks>
    /// True for the host that carries out the queued runs (the ETL host). False for a host that carries out runs at once beside it (an API serving a hub's
    /// chat turns): it starts and answers at-once runs, and leaves the queue, the escalation timer and the watched-pipeline sweep to the host that takes them,
    /// which would otherwise run them twice. Acted on only for a host that carries out runs (<see cref="HostsRuns"/>). Required: a row that leaves it unstated is
    /// refused when the host starts.
    /// </remarks>
    bool? HostsQueuedRuns { get; }
}
