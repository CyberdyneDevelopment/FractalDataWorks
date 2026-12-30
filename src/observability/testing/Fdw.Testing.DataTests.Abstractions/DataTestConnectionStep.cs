namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Given the connection "&lt;connection&gt;": the configured connection the scenario reads through.</summary>
public sealed class DataTestConnectionStep : IDataTestStep
{
    /// <summary>Initializes a new instance of the <see cref="DataTestConnectionStep"/> class.</summary>
    /// <param name="connection">The connection's name.</param>
    public DataTestConnectionStep(string connection)
    {
        Connection = connection;
    }

    /// <summary>Gets the connection's name.</summary>
    public string Connection { get; }
}
