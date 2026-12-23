using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Testing.DataTests.Abstractions.Tests.TestKeywords;

/// <summary>The typed step of this project's own keyword, Verify: no two rows of a data set share a column's value.</summary>
public sealed class DuplicateFreeStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DuplicateFreeStep"/> class.</summary>
    /// <param name="dataSet">The data set's name.</param>
    /// <param name="column">The column's name.</param>
    public DuplicateFreeStep(string dataSet, string column)
    {
        DataSet = dataSet;
        Column = column;
    }

    /// <summary>Gets the data set's name.</summary>
    public string DataSet { get; }

    /// <summary>Gets the column's name.</summary>
    public string Column { get; }
}
