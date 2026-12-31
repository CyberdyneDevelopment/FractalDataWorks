using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Collections.Attributes;
using Fdw.Conventions;

namespace Fdw.Calculations.Abstractions.CalculationTypeOptions;

/// <summary>
/// Percentile calculation type - returns the value at the given percentile rank.
/// Uses linear interpolation between adjacent values.
/// </summary>
/// <remarks>
/// The <c>parameter</c> value specifies the percentile as a fraction in [0.0, 1.0].
/// Defaults to 0.5 (median) when no parameter is supplied.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(CalculationTypes), "Percentile", RestrictToCurrentCompilation = true)]
public sealed class PercentileCalculationType : CalculationTypeBase
{
    /// <summary>The percentile taken when the calculation states none: the median.</summary>
    [PlatformDefault]
    private const double MedianPercentile = 0.5;

    /// <summary>
    /// Initializes a new instance of the <see cref="PercentileCalculationType"/> class.
    /// </summary>
    public PercentileCalculationType() : base(
        name: "Percentile",
        category: "Aggregation",
        description: "Returns the value at the requested percentile of all values",
        calculate: (rows, col, parameter) =>
        {
            var values = new List<decimal>();
            foreach (var r in rows)
                if (r.TryGetValue<decimal>(col, out var v)) values.Add(v);

            if (values.Count == 0)
                return 0m;

            values.Sort();
            var p = (double)(parameter ?? MedianPercentile);
            var index = p * (values.Count - 1);
            var lower = (int)index;
            var upper = lower + 1;
            var fraction = DecimalValues.FromDouble(index - lower);

            if (upper >= values.Count)
                return values[lower];

            return values[lower] + fraction * (values[upper] - values[lower]);
        },
        toSql: (col, parameter) =>
        {
            var p = parameter ?? MedianPercentile;
            return $"PERCENTILE_CONT({p}) WITHIN GROUP (ORDER BY {col})";
        })
    { }
}
