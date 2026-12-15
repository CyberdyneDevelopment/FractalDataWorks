using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Compares the two moments exactly; the zone does not change the answer.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DateGranularities), "Instant")]
public sealed class InstantDateGranularity : DateGranularityBase
{
    /// <summary>Initializes a new instance of the <see cref="InstantDateGranularity"/> class.</summary>
    public InstantDateGranularity()
        : base("Instant", "Compares the two moments exactly; the zone does not change the answer.")
    {
    }

    /// <inheritdoc/>
    /// <remarks>Two instants, not two wall times: an hour the clocks repeat is not read twice.</remarks>
    public override int Compare(DateTimeOffset at, DateTimeOffset moment, TimeZoneInfo zone) => at.CompareTo(moment);

    /// <inheritdoc/>
    public override DateTime Cut(DateTime wall) => wall;
}
