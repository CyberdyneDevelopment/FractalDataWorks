namespace Fdw.Services.Hosts.Abstractions;

/// <summary>
/// This host's pipeline runs as its PipelineRuns row states them: read once, when the host registers its services, and the one value every reader of the
/// operational store and of the run modes the host carries out takes.
/// </summary>
/// <remarks>
/// No reader names a store itself. Every host has a row, and a host without one does not start; a reader that is handed no store answers with a failure.
/// </remarks>
public interface IHostPipelineRuns
{
    /// <summary>Gets the name of the host, which is the name of its PipelineRuns row.</summary>
    string HostName { get; }

    /// <summary>Gets the operational store the host's row names; <see langword="null"/> only in a value built with none, which no started host holds.</summary>
    string? OperationalConnection { get; }

    /// <summary>Gets a value indicating whether the host carries out runs at once: its row names its operational store and says it carries out runs.</summary>
    bool HostsAtOnceRuns { get; }

    /// <summary>Gets a value indicating whether the host takes up queued runs: it carries out runs and its row says it takes them up.</summary>
    bool HostsQueuedRuns { get; }
}
