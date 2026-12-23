namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Then "&lt;dataSet&gt;" holds &lt;comparison&gt; &lt;count&gt; rows, or Expect "&lt;dataSet&gt;" to hold them: the data set's row count, compared.</summary>
public sealed class DataTestRowCountStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestRowCountStep"/> class.</summary>
    /// <param name="dataSet">The data set's name.</param>
    /// <param name="comparison">How the count is compared.</param>
    /// <param name="count">The count the step states.</param>
    public DataTestRowCountStep(string dataSet, IDataTestRowCountComparison comparison, long count)
    {
        DataSet = dataSet;
        Comparison = comparison;
        Count = count;
    }

    /// <summary>Gets the data set's name.</summary>
    public string DataSet { get; }

    /// <summary>Gets how the count is compared.</summary>
    public IDataTestRowCountComparison Comparison { get; }

    /// <summary>Gets the count the step states.</summary>
    public long Count { get; }
}
