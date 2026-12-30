using System;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>A hold that stands, with the key it holds (FDW-8012).</summary>
/// <param name="Key">The key, as a pipeline states it: the text the hold is placed and released by.</param>
/// <param name="HeldBy">The durable id of the person who placed the hold.</param>
/// <param name="HeldAt">When the hold was placed, on the database's clock.</param>
/// <param name="Reason">Why the key is held, as the person stated it.</param>
public sealed record PipelineKeyStandingHold(string Key, Guid HeldBy, DateTimeOffset HeldAt, string Reason);
