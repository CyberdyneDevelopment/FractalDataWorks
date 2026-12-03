using System;
using System.Collections.Generic;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// What one pipeline run needs before it may start: the tables it writes, how many runs the platform
/// allows at once (FDW-3085), and how many runs of its own pipeline are allowed at once (FDW-3117).
/// </summary>
/// <remarks>
/// The scheduler reads nothing but this, so it knows nothing about pipelines. The limits ride on the claim because they are settings
/// that can change while runs wait: each run is judged by the values read when it was accepted. No claim takes the whole host (FDW-8763): a run is held back by a limit or by a run that
/// writes a table it writes, and by nothing else.
/// </remarks>
/// <param name="Run">Which run it is: the execution, the pipeline and the tenant the run belongs to (runs with no tenant count together).</param>
/// <param name="WriteKeys">The tables the run writes, one key each; two runs that share a key take turns. Empty for a run that writes nothing.</param>
/// <param name="ServerLimit">The most runs in flight on the host while this run is among them; at least one.</param>
/// <param name="TenantLimit">The most runs in flight for this run's tenant while this run is among them; at least one.</param>
/// <param name="Cap">How many runs of the run's pipeline may be in flight at once, or <see langword="null"/> for a run whose pipeline does not state it.</param>
public sealed record PipelineRunClaim(PipelineRunIdentity Run, IReadOnlySet<string> WriteKeys, int ServerLimit, int TenantLimit, PipelineRunCap? Cap)
{
    /// <summary>Gets the tenant the run belongs to, or <see langword="null"/> for a run that belongs to none.</summary>
    public Guid? TenantId => Run.TenantId;

    /// <summary>
    /// Gets the key the run's pipeline states for it, as the pipeline's template expands for the run (FDW-8012), or <see langword="null"/> when the pipeline states none, or its template cannot be expanded for
    /// the run (the claim step then refuses the run). The scheduler's rules do not read it; the run queue answers it.
    /// </summary>
    public string? StatedKey { get; init; }

    /// <summary>Claims the tables a run writes.</summary>
    /// <param name="run">Which run it is.</param>
    /// <param name="writeKeys">The tables the run writes.</param>
    /// <param name="limits">The limits read for the run.</param>
    /// <param name="cap">How many runs of the run's pipeline may be in flight at once, if its pipeline states it.</param>
    /// <returns>The claim.</returns>
    public static PipelineRunClaim Writing(PipelineRunIdentity run, IEnumerable<string> writeKeys, PipelineRunLimitValues limits, PipelineRunCap? cap)
    {
        return new PipelineRunClaim(run, new HashSet<string>(writeKeys, StringComparer.OrdinalIgnoreCase), limits.PerServer, limits.PerTenant, cap);
    }
}
