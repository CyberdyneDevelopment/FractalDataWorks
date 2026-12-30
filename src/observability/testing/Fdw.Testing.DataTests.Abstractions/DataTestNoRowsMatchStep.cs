namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Then no rows of "&lt;dataSet&gt;" match &lt;filter&gt;: no row of the data set matches the filter.</summary>
public sealed class DataTestNoRowsMatchStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestNoRowsMatchStep"/> class.</summary>
    /// <param name="dataSet">The data set's name.</param>
    /// <param name="filter">The filter, as written.</param>
    public DataTestNoRowsMatchStep(string dataSet, string filter)
    {
        DataSet = dataSet;
        Filter = filter;
    }

    /// <summary>Gets the data set's name.</summary>
    public string DataSet { get; }

    /// <summary>Gets the filter, as written.</summary>
    public string Filter { get; }
}
