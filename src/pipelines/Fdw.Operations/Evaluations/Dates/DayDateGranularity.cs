using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Compares the day each moment falls on, on the calendar of the zone.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DateGranularities), "Day")]
public sealed class DayDateGranularity : DateGranularityBase
{
    /// <summary>Initializes a new instance of the <see cref="DayDateGranularity"/> class.</summary>
    public DayDateGranularity()
        : base("Day", "Compares the day each moment falls on, on the calendar of the zone.")
    {
    }

    /// <inheritdoc/>
    public override DateTime Cut(DateTime wall) => wall.Date;
}
