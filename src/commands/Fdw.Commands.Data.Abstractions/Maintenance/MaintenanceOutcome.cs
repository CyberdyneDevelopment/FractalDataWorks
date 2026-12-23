using System.Collections.Generic;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>The answer of a maintenance command (FDW-10372).</summary>
/// <param name="Actions">What was done, in order. Empty when there was nothing to do.</param>
/// <param name="Rows">The rows deleted; zero for a command that deletes none.</param>
public sealed record MaintenanceOutcome(IReadOnlyList<MaintenanceAction> Actions, long Rows);
