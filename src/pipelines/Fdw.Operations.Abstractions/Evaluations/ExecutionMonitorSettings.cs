namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The ExecutionMonitor settings a host states (FDW-9502), read once when the type registers, and read by the sweeps of the ETL and scheduler hosts: the default is declared on the ExecutionMonitor evaluation type, and a
/// host changes it with <c>ServiceTypeDefaults.Override</c> or in its configuration.
/// </summary>
public sealed class ExecutionMonitorSettings
{
    /// <summary>Initializes a new instance of the <see cref="ExecutionMonitorSettings"/> class.</summary>
    /// <param name="sweepSeconds">How many seconds pass between two passes of each ExecutionMonitor sweep.</param>
    public ExecutionMonitorSettings(int sweepSeconds)
    {
        SweepSeconds = sweepSeconds;
    }

    /// <summary>Gets how many seconds pass between two passes of each ExecutionMonitor sweep.</summary>
    public int SweepSeconds { get; }
}
