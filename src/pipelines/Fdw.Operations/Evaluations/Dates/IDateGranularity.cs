using System;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>The unit a Date evaluation compares two moments at (FDW-9500).</summary>
public interface IDateGranularity : ITypeOption<int, IDateGranularity>
{
    /// <summary>Compares two moments at this unit, both read in <paramref name="zone"/>.</summary>
    /// <param name="at">The moment of what is judged.</param>
    /// <param name="moment">The moment the evaluation states.</param>
    /// <param name="zone">The evaluation's time zone.</param>
    /// <returns>Less than zero when <paramref name="at"/> falls before <paramref name="moment"/> at this unit, zero when in the same unit, more than zero when after.</returns>
    int Compare(DateTimeOffset at, DateTimeOffset moment, TimeZoneInfo zone);
}
