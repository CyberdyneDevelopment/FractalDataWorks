using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Fdw.Testing.Results.Reading;

/// <summary>
/// Where each scenario and each Outline row stands in one feature file (FDW-9685, from TechCom's TC-1559): what makes a scenario the same
/// scenario from run to run.
/// </summary>
/// <remarks>
/// A pickle points to its scenario by node ids (<c>astNodeIds</c>): the scenario's, and for an Outline row the row's too. Those ids are not stable
/// between runs, so they are read here only to find the place: the scenario's name as the file writes it, and a row's Examples table and row,
/// each counted from 1. A Background makes no scenario, and a Rule's scenarios are its children.
/// </remarks>
internal sealed class DocumentPlaces
{
    private DocumentPlaces()
    {
    }

    /// <summary>Gets each scenario's name as the file writes it, by its node id.</summary>
    public Dictionary<string, string> Scenarios { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets each Outline row's Examples table and row, by its node id.</summary>
    public Dictionary<string, (int Examples, int Row)> Rows { get; } = new(StringComparer.Ordinal);

    /// <summary>Reads the places of one feature file's document.</summary>
    /// <param name="document">The <c>gherkinDocument</c> message.</param>
    /// <returns>Its scenarios and rows.</returns>
    public static DocumentPlaces Of(JsonElement document)
    {
        var places = new DocumentPlaces();
        if (document.TryGetProperty("feature", out var feature) && feature.ValueKind == JsonValueKind.Object)
        {
            places.Walk(feature);
        }

        return places;
    }

    private void Walk(JsonElement parent)
    {
        if (!parent.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var child in children.EnumerateArray())
        {
            if (child.TryGetProperty("rule", out var rule))
            {
                Walk(rule);
            }
            else if (child.TryGetProperty("scenario", out var scenario) && JsonText.Of(scenario, "id") is { } id)
            {
                Scenarios[id] = JsonText.Of(scenario, "name") ?? string.Empty;
                Examples(scenario);
            }
        }
    }

    private void Examples(JsonElement scenario)
    {
        if (!scenario.TryGetProperty("examples", out var tables) || tables.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var table = 0;
        foreach (var examples in tables.EnumerateArray())
        {
            table++;
            if (!examples.TryGetProperty("tableBody", out var body) || body.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var row = 0;
            foreach (var cells in body.EnumerateArray())
            {
                row++;
                if (JsonText.Of(cells, "id") is { } id)
                {
                    Rows[id] = (table, row);
                }
            }
        }
    }
}
