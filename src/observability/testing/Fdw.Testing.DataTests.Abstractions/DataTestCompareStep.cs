namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Compare the data set "&lt;dataSet&gt;" to the data set "&lt;comparedDataSet&gt;": the two data sets' rows are compared.</summary>
public sealed class DataTestCompareStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestCompareStep"/> class.</summary>
    /// <param name="dataSet">The data set compared.</param>
    /// <param name="comparedDataSet">The data set it is compared with.</param>
    public DataTestCompareStep(string dataSet, string comparedDataSet)
    {
        DataSet = dataSet;
        ComparedDataSet = comparedDataSet;
    }

    /// <summary>Gets the data set compared.</summary>
    public string DataSet { get; }

    /// <summary>Gets the data set it is compared with.</summary>
    public string ComparedDataSet { get; }
}
