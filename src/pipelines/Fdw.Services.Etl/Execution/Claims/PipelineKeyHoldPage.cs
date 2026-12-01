using System.Collections.Generic;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>One page of the holds that stand in a tenant (FDW-8012).</summary>
/// <param name="Holds">The holds of the page, the oldest first.</param>
/// <param name="Total">How many holds stand in the tenant.</param>
public sealed record PipelineKeyHoldPage(IReadOnlyList<PipelineKeyStandingHold> Holds, int Total);
