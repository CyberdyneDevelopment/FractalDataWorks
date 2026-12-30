using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The "exactly" comparison: as many rows as stated.</summary>
[TypeOption(typeof(DataTestRowCountComparisons), "Exactly")]
public sealed class ExactlyDataTestRowCountComparison : DataTestRowCountComparisonBase
{
    /// <summary>Initializes a new instance of the <see cref="ExactlyDataTestRowCountComparison"/> class.</summary>
    public ExactlyDataTestRowCountComparison()
        : base("Exactly", "exactly") { }

    /// <inheritdoc />
    public override bool Holds(long actual, long expected) => actual == expected;
}
