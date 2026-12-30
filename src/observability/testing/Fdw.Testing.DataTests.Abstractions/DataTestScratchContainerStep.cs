namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Given a scratch container "&lt;container&gt;" with these rows: rows the test supplies, kept in a container of the run's own.</summary>
public sealed class DataTestScratchContainerStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestScratchContainerStep"/> class.</summary>
    /// <param name="container">The scratch container's name.</param>
    /// <param name="rows">The rows, the first the column names.</param>
    public DataTestScratchContainerStep(string container, DataTestTable rows)
    {
        Container = container;
        Rows = rows;
    }

    /// <summary>Gets the scratch container's name.</summary>
    public string Container { get; }

    /// <summary>Gets the rows, the first the column names.</summary>
    public DataTestTable Rows { get; }
}
