using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gherkin;
using Gherkin.Ast;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>The tests of one feature file, in the order Cucumber compiles its pickles.</summary>
internal static class DataTestOutline
{
    public static IReadOnlyList<DataTestOutlineTest> Read(string text, string language)
    {
        using var reader = new StringReader(text);
        var feature = new Parser().Parse(
            new TokenScanner(reader), new DataTestOutlineTokenMatcher(new GherkinDialectProvider(language))).Feature;
        if (feature is null) return [];

        var tests = new List<DataTestOutlineTest>();
        foreach (var child in feature.Children)
        {
            if (child is Scenario scenario)
                tests.AddRange(Tests(scenario, Names(feature.Tags)));
            else if (child is Rule rule)
                tests.AddRange(rule.Children.OfType<Scenario>().SelectMany(found => Tests(found, Names(feature.Tags.Concat(rule.Tags)))));
        }

        return tests;
    }

    private static IEnumerable<DataTestOutlineTest> Tests(Scenario scenario, IReadOnlyList<string> above)
    {
        var tags = above.Concat(Names(scenario.Tags)).ToList();
        var examples = scenario.Examples.ToList();
        if (examples.Count == 0)
            return [new DataTestOutlineTest(scenario.Name, scenario.Location.Line, tags)];

        return examples.SelectMany(table => (table.TableBody ?? []).Select(row => new DataTestOutlineTest(
            $"{scenario.Name} ({string.Join(", ", row.Cells.Select(cell => cell.Value))})",
            row.Location.Line,
            [.. tags, .. Names(table.Tags)])));
    }

    private static IReadOnlyList<string> Names(IEnumerable<Tag> tags) => [.. tags.Select(tag => tag.Name.TrimStart('@'))];
}
