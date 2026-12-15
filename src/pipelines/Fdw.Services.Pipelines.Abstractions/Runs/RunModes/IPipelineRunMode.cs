using Fdw.Collections;

namespace Fdw.Services.Pipelines.Abstractions.Runs;

/// <summary>How a pipeline run is carried out once it is started (FDW-6131): queued for the host's executor, or run at once in the host that took the request.</summary>
public interface IPipelineRunMode : ITypeOption<int, IPipelineRunMode>
{
    /// <summary>
    /// Gets a value indicating whether a run of this mode waits in the queue the host's executor takes up: only a host that takes up queued runs carries it
    /// out (<c>IHostPipelineRuns.HostsQueuedRuns</c>, which the host's PipelineRuns row states).
    /// </summary>
    bool UsesQueue { get; }
}
