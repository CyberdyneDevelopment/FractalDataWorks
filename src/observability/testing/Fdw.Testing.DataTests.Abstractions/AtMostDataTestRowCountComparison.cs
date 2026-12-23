using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The "at most" comparison: no more rows than stated.</summary>
[TypeOption(typeof(DataTestRowCountComparisons), "AtMost")]
public sealed class AtMostDataTestRowCountComparison : DataTestRowCountComparisonBase
{
    /// <summary>Initializes a new instance of the <see cref="AtMostDataTestRowCountComparison"/> class.</summary>
    public AtMostDataTestRowCountComparison()
        : base("AtMost", "at most") { }

    /// <inheritdoc />
    public override bool Holds(long actual, long expected) => actual <= expected;
}
