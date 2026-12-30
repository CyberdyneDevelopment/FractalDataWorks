namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>When the data set "&lt;dataSet&gt;" is read: the scenario reads the data set's rows.</summary>
public sealed class DataTestDataSetReadStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestDataSetReadStep"/> class.</summary>
    /// <param name="dataSet">The data set's name.</param>
    public DataTestDataSetReadStep(string dataSet)
    {
        DataSet = dataSet;
    }

    /// <summary>Gets the data set's name.</summary>
    public string DataSet { get; }
}
