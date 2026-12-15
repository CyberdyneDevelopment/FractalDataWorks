using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Compares the minute each moment falls in, on the wall clock of the zone.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DateGranularities), "Minute")]
public sealed class MinuteDateGranularity : DateGranularityBase
{
    /// <summary>Initializes a new instance of the <see cref="MinuteDateGranularity"/> class.</summary>
    public MinuteDateGranularity()
        : base("Minute", "Compares the minute each moment falls in, on the wall clock of the zone.")
    {
    }

    /// <inheritdoc/>
    public override DateTime Cut(DateTime wall) => new DateTime(wall.Year, wall.Month, wall.Day, wall.Hour, wall.Minute, 0, wall.Kind);
}
