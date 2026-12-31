namespace Fdw.ResultCodeReport;

/// <summary>How a run of the <c>fix</c> command ended (FDW-5794).</summary>
public sealed class FixOutcome
{
    /// <summary>Initializes a new instance of the <see cref="FixOutcome"/> class.</summary>
    /// <param name="exitCode">0 when it ended; otherwise the code of the refusal.</param>
    /// <param name="refusal">The reason, for a non-zero exit code.</param>
    /// <param name="report">The report, for exit code 0 and for a refusal after the fix has run.</param>
    public FixOutcome(int exitCode, string? refusal, FixReport? report)
    {
        ExitCode = exitCode;
        Refusal = refusal;
        Report = report;
    }

    /// <summary>Gets the exit code: 0 done; 1 a project cannot be relied on; 2 an argument; 3 nothing to analyse; 4 a check before writing failed; 5 the passes do not settle: one finds what the one before it found and changes something again; 6 a file could not be written; 7 the solve refused (a member with no key, or two projects giving one member one key).</summary>
    public int ExitCode { get; }

    /// <summary>Gets why the run stopped; null when it did not.</summary>
    public string? Refusal { get; }

    /// <summary>Gets what the run did; for a run that stopped after the fix ran it says so, with the refusal and nothing written, and for a run that stopped before, null.</summary>
    public FixReport? Report { get; }

    /// <summary>A run that stopped.</summary>
    /// <param name="exitCode">The code.</param>
    /// <param name="refusal">The reason.</param>
    /// <returns>The outcome.</returns>
    public static FixOutcome Stopped(int exitCode, string refusal) => new(exitCode, refusal, null);
}
