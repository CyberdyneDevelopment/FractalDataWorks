using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Tests;

/// <summary>
/// The pipeline runs a test's host states, as its PipelineRuns row would: the operational store it names and whether it takes up queued runs. A test changes them
/// where a scenario changes the host's row.
/// </summary>
internal sealed class StatedPipelineRuns : IHostPipelineRuns
{
    /// <summary>Initializes a new instance of the <see cref="StatedPipelineRuns"/> class.</summary>
    /// <param name="operationalConnection">The operational store the row names, or <see langword="null"/> for a host with no row.</param>
    /// <param name="takesQueuedRuns">Whether the row says the host takes up queued runs.</param>
    /// <param name="carriesOutRuns">Whether the row says the host carries out runs.</param>
    public StatedPipelineRuns(string? operationalConnection = null, bool takesQueuedRuns = true, bool carriesOutRuns = true)
    {
        OperationalConnection = operationalConnection;
        TakesQueuedRuns = takesQueuedRuns;
        CarriesOutRuns = carriesOutRuns;
    }

    /// <inheritdoc/>
    public string HostName { get; init; } = "Fdw.Etl.Server";

    /// <inheritdoc/>
    public string? OperationalConnection { get; set; }

    /// <summary>Gets or sets a value indicating whether the row says the host takes up queued runs.</summary>
    public bool TakesQueuedRuns { get; set; }

    /// <summary>Gets or sets a value indicating whether the row says the host carries out runs.</summary>
    public bool CarriesOutRuns { get; set; }

    /// <inheritdoc/>
    public bool HostsAtOnceRuns => CarriesOutRuns && OperationalConnection is { Length: > 0 };

    /// <inheritdoc/>
    public bool HostsQueuedRuns => HostsAtOnceRuns && TakesQueuedRuns;
}
