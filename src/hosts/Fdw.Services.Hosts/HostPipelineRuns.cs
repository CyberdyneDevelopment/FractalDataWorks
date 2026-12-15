using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Hosts;

/// <summary>This host's pipeline runs, as its PipelineRuns row states them when the host registers its services.</summary>
public sealed class HostPipelineRuns : IHostPipelineRuns
{
    private readonly bool _carriesOutRuns;
    private readonly bool _takesQueuedRuns;

    /// <summary>Initializes a new instance of the <see cref="HostPipelineRuns"/> class.</summary>
    /// <param name="hostName">The host's name, which is the name of its PipelineRuns row.</param>
    /// <param name="operationalConnection">The operational store the row names; a started host always has one.</param>
    /// <param name="carriesOutRuns">Whether the row says the host carries out runs.</param>
    /// <param name="takesQueuedRuns">Whether the row says the host takes up queued runs.</param>
    public HostPipelineRuns(string hostName, string? operationalConnection, bool carriesOutRuns, bool takesQueuedRuns)
    {
        HostName = hostName;
        OperationalConnection = operationalConnection;
        _carriesOutRuns = carriesOutRuns;
        _takesQueuedRuns = takesQueuedRuns;
    }

    /// <inheritdoc/>
    public string HostName { get; }

    /// <inheritdoc/>
    public string? OperationalConnection { get; }

    /// <inheritdoc/>
    public bool HostsAtOnceRuns => _carriesOutRuns && OperationalConnection is { Length: > 0 };

    /// <inheritdoc/>
    public bool HostsQueuedRuns => HostsAtOnceRuns && _takesQueuedRuns;
}
