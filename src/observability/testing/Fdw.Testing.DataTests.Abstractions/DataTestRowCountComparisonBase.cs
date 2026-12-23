using Fdw.Collections;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Base class for row count comparisons. The comparison's name is <see cref="TypeOptionBase{TKey,T}.Name"/>.</summary>
public abstract class DataTestRowCountComparisonBase : TypeOptionBase<DataTestRowCountComparisonBase>, IDataTestRowCountComparison
{
    /// <summary>Initializes a new instance of the <see cref="DataTestRowCountComparisonBase"/> class.</summary>
    /// <param name="name">The comparison's name.</param>
    /// <param name="words">The words a step writes for it.</param>
    protected DataTestRowCountComparisonBase(string name, string words)
        : base(name)
    {
        Words = words;
    }

    /// <inheritdoc />
    public string Words { get; }

    /// <inheritdoc />
    public abstract bool Holds(long actual, long expected);
}
