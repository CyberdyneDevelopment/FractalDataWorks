namespace Fdw.Services.Etl.Abstractions.Evaluations;

/// <summary>The levels that can state evaluations on waiting runs, as an evaluation names its owner and as a mode names the levels it applies to (FDW-3161).</summary>
public static class WaitEvaluationOwners
{
    /// <summary>The server states evaluations that apply to every pipeline and schedule that takes them.</summary>
    public const string Server = "Server";

    /// <summary>A pipeline states evaluations of its own.</summary>
    public const string Pipeline = "Pipeline";

    /// <summary>A schedule states evaluations of its own.</summary>
    public const string Schedule = "Schedule";
}
