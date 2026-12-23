namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>An entry of a configuration schema that is not complete, and why.</summary>
internal sealed class DataTestSchemaProblem
{
    public DataTestSchemaProblem(string entry, string reason)
    {
        Entry = entry;
        Reason = reason;
    }

    public string Entry { get; }

    public string Reason { get; }
}
