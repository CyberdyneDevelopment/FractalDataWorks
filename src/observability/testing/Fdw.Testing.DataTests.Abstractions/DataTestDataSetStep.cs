namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Given the data set "&lt;dataSet&gt;": the scenario reads this data set.</summary>
public sealed class DataTestDataSetStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestDataSetStep"/> class.</summary>
    /// <param name="dataSet">The data set's name.</param>
    public DataTestDataSetStep(string dataSet)
    {
        DataSet = dataSet;
    }

    /// <summary>Gets the data set's name.</summary>
    public string DataSet { get; }
}
