using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Compares the hour each moment falls in, on the wall clock of the zone.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DateGranularities), "Hour")]
public sealed class HourDateGranularity : DateGranularityBase
{
    /// <summary>Initializes a new instance of the <see cref="HourDateGranularity"/> class.</summary>
    public HourDateGranularity()
        : base("Hour", "Compares the hour each moment falls in, on the wall clock of the zone.")
    {
    }

    /// <inheritdoc/>
    public override DateTime Cut(DateTime wall) => new DateTime(wall.Year, wall.Month, wall.Day, wall.Hour, 0, 0, wall.Kind);
}
