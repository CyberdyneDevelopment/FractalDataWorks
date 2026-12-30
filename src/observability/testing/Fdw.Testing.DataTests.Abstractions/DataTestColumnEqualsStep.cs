namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Then the column "&lt;column&gt;" of "&lt;dataSet&gt;" equals "&lt;value&gt;": every row's value in the column equals the value.</summary>
public sealed class DataTestColumnEqualsStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestColumnEqualsStep"/> class.</summary>
    /// <param name="dataSet">The data set's name.</param>
    /// <param name="column">The column's name.</param>
    /// <param name="value">The value, as written.</param>
    public DataTestColumnEqualsStep(string dataSet, string column, string value)
    {
        DataSet = dataSet;
        Column = column;
        Value = value;
    }

    /// <summary>Gets the data set's name.</summary>
    public string DataSet { get; }

    /// <summary>Gets the column's name.</summary>
    public string Column { get; }

    /// <summary>Gets the value, as written.</summary>
    public string Value { get; }
}
