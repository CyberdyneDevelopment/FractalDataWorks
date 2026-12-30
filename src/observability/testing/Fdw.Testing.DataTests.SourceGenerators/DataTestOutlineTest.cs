using System.Collections.Generic;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>One test to emit: a scenario, or one Examples row of an outline, at its line of the feature file.</summary>
internal sealed class DataTestOutlineTest
{
    public DataTestOutlineTest(string title, int line, IReadOnlyList<string> tags)
    {
        Title = title;
        Line = line;
        Tags = tags;
    }

    public string Title { get; }

    public int Line { get; }

    public IReadOnlyList<string> Tags { get; }
}
