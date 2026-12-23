using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>Writes the Gherkin feature of one container: a scenario for each key that promises something, and one for each required field.</summary>
internal static class DataTestSchemaFeature
{
    // The fields that say which row of a container that keeps versions is the current one, and the value each has in it.
    private static readonly (string Field, string Value)[] Current = [("IsCurrent", "true"), ("IsDeleted", "false")];

    /// <summary>Writes the feature.</summary>
    /// <param name="schema">The schema, with no problems.</param>
    /// <param name="container">One of its containers.</param>
    /// <param name="uri">The schema file's path from the project.</param>
    /// <returns>The feature's text; empty when the container promises nothing.</returns>
    public static string Write(DataTestSchema schema, DataTestSchemaContainer container, string uri)
    {
        List<(string Title, string Step)> scenarios =
        [
            .. container.Keys.Where(DataTestSchemaKeyRules.IsUnique).Select(key => Unique(container, key)),
            .. container.Keys.Where(DataTestSchemaKeyRules.IsReference).Select(key => Reference(container, key, schema.Referenced(key))),
            .. container.RequiredFields.Select(field => (
                $"{container.Name}.{field} is never empty",
                $"no row of the container \"{container.Address}\" is empty in \"{field}\"")),
        ];
        if (scenarios.Count == 0) return string.Empty;

        // The steps are English whatever language the project's own features are written in.
        var feature = new StringBuilder("# language: en\n");
        feature.Append("Feature: ").Append(container.Address).Append('\n');
        feature.Append("  Written from ").Append(uri).Append(".\n");
        foreach (var (title, step) in scenarios)
            feature.Append("\n  Scenario: ").Append(title).Append("\n    Then ").Append(step).Append('\n');
        return feature.ToString();
    }

    private static (string Title, string Step) Unique(DataTestSchemaContainer container, DataTestSchemaKey key)
    {
        var fields = string.Join(", ", key.Fields);
        var filter = DataTestSchemaKeyRules.ReadsCurrentRowsOnly(key) ? CurrentRows(container) : string.Empty;
        return (
            $"{container.Name} key {key.Name} holds each {fields} once",
            $"no two rows of the container \"{container.Address}\"{(filter.Length == 0 ? string.Empty : " that match " + filter)} share \"{fields}\"");
    }

    private static (string Title, string Step) Reference(
        DataTestSchemaContainer container, DataTestSchemaKey key, (DataTestSchemaContainer Container, DataTestSchemaKey Key) referenced)
    {
        var fields = string.Join(", ", key.Fields);
        return (
            $"{container.Name} key {key.Name} holds only a {fields} that {referenced.Container.Name} holds",
            $"every \"{fields}\" of the container \"{container.Address}\" is held by \"{string.Join(", ", referenced.Key.Fields)}\" of the container \"{referenced.Container.Address}\"");
    }

    private static string CurrentRows(DataTestSchemaContainer container)
        => string.Join(" AND ", Current.SelectMany(current => container.Fields
            .Where(field => string.Equals(field, current.Field, StringComparison.OrdinalIgnoreCase))
            .Select(field => $"{field} == {current.Value}")));
}
