namespace Fdw.Services.Etl.Execution;

/// <summary>The answer of <see cref="PipelineRunStartGate"/>.</summary>
/// <param name="Starts">Whether to run the run.</param>
/// <param name="KeepsClaim">Whether to leave the run's claim in place.</param>
internal sealed record PipelineRunGateAnswer(bool Starts, bool KeepsClaim)
{
    /// <summary>Gets the answer that runs the run.</summary>
    public static PipelineRunGateAnswer Run { get; } = new(true, false);

    /// <summary>Gets the answer for a run that is waiting or has ended.</summary>
    public static PipelineRunGateAnswer Leave { get; } = new(false, false);

    /// <summary>Gets the answer for a run that is running elsewhere.</summary>
    public static PipelineRunGateAnswer RunsElsewhere { get; } = new(false, true);
}
