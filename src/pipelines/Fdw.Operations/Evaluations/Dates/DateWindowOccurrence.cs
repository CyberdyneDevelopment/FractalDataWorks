using System;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>One occurrence of a DateWindow evaluation's window (FDW-9500): it is open from <paramref name="Start"/> and closed from <paramref name="End"/>.</summary>
/// <param name="Start">When the occurrence opens.</param>
/// <param name="End">When it closes; a moment at the end is outside it.</param>
public sealed record DateWindowOccurrence(DateTimeOffset Start, DateTimeOffset End)
{
    /// <summary>Whether a moment is inside the occurrence.</summary>
    /// <param name="at">The moment.</param>
    /// <returns>Whether it is at or after the start and before the end.</returns>
    public bool Holds(DateTimeOffset at) => at >= Start && at < End;
}
