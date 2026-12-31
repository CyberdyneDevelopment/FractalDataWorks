namespace Fdw.ResultCodeReport;

/// <summary>How a run of <c>fix refresh</c> ended (FDW-6097).</summary>
public sealed class RefreshOutcome
{
    /// <summary>Initializes a new instance of the <see cref="RefreshOutcome"/> class.</summary>
    /// <param name="exitCode">0 when it ended; otherwise the code of the refusal.</param>
    /// <param name="refusal">The reason, for a non-zero exit code.</param>
    /// <param name="report">The report, for exit code 0 and for a refusal after the refresh has run.</param>
    /// <param name="patch">The lines the run changes, or would have changed; empty when none; null for a run that stopped before the refresh ran.</param>
    public RefreshOutcome(int exitCode, string? refusal, RefreshReport? report, string? patch)
    {
        ExitCode = exitCode;
        Refusal = refusal;
        Report = report;
        Patch = patch;
    }

    /// <summary>Gets the exit code: 0 done; 1 a project cannot be relied on; 2 an argument or the moves file; 3 nothing to analyse; 4 a check before writing failed; 5 a second pass changed something; 6 a file could not be written; 7 the solve refused (a member with no key, or two projects giving one member one key); 8 the FDW065 proof failed.</summary>
    public int ExitCode { get; }

    /// <summary>Gets why the run stopped; null when it did not.</summary>
    public string? Refusal { get; }

    /// <summary>Gets what the run did; for a run that stopped after the refresh ran it says so, with the refusal and nothing written, and for a run that stopped before, null.</summary>
    public RefreshReport? Report { get; }

    /// <summary>Gets the patch: the lines the run changes, or would have changed when it refused; null for a run that stopped before the refresh ran.</summary>
    public string? Patch { get; }

    /// <summary>A run that stopped before the refresh ran.</summary>
    /// <param name="exitCode">The code.</param>
    /// <param name="refusal">The reason.</param>
    /// <returns>The outcome.</returns>
    public static RefreshOutcome Stopped(int exitCode, string refusal) => new(exitCode, refusal, null, null);
}
