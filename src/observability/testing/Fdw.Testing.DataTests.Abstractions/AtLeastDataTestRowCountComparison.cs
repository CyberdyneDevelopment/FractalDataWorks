using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The "at least" comparison: no fewer rows than stated.</summary>
[TypeOption(typeof(DataTestRowCountComparisons), "AtLeast")]
public sealed class AtLeastDataTestRowCountComparison : DataTestRowCountComparisonBase
{
    /// <summary>Initializes a new instance of the <see cref="AtLeastDataTestRowCountComparison"/> class.</summary>
    public AtLeastDataTestRowCountComparison()
        : base("AtLeast", "at least") { }

    /// <inheritdoc />
    public override bool Holds(long actual, long expected) => actual >= expected;
}
