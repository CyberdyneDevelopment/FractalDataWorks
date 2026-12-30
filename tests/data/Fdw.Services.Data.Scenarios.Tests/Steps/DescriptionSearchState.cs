using System;
using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What one description search scenario made, so later steps ask for it and the hook removes it.</summary>
internal sealed class DescriptionSearchState
{
    private readonly Dictionary<string, string> _words = new(StringComparer.Ordinal);

    /// <summary>The data sets the scenario created, by the word the scenario calls each one.</summary>
    internal Dictionary<string, Made> DataSets { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether the scenario set the search reach, so the hook puts it back.</summary>
    internal bool ReachSet { get; set; }

    /// <summary>The record the server held for the search reach before the scenario set one; read once, so the hook puts back that record.</summary>
    internal ReachFound? ReachBefore { get; set; }

    /// <summary>The name of the data set the fixture broke; null until a step asks for it.</summary>
    internal string? BrokenName { get; set; }

    /// <summary>The data set the scenario calls <paramref name="alias"/>.</summary>
    internal Made DataSet(string alias) => DataSets.TryGetValue(alias, out var made)
        ? made
        : throw new InvalidOperationException($"The scenario asks for the data set '{alias}' before it created it.");

    /// <summary>The text a word in braces stands for: one no other data set holds, the same each time the scenario writes it.</summary>
    internal string Word(string key)
    {
        if (!_words.TryGetValue(key, out var word))
            _words[key] = word = $"q{key}{Guid.NewGuid().ToString("N")[..12]}";
        return word;
    }

    /// <summary>The text with every word in braces replaced by what it stands for.</summary>
    internal string Expand(string text)
    {
        var open = text.IndexOf('{', StringComparison.Ordinal);
        while (open >= 0)
        {
            var found = text.AsSpan(open).IndexOf('}');
            if (found < 0)
                throw new InvalidOperationException($"The text '{text}' opens a brace it never closes.");
            var close = open + found;
            text = string.Concat(text.AsSpan(0, open), Word(text[(open + 1)..close]), text.AsSpan(close + 1));
            open = text.IndexOf('{', StringComparison.Ordinal);
        }

        return text;
    }

    /// <summary>A data set the scenario created: its name, the description it was given and, for a description of two parts, its first part.</summary>
    /// <param name="Fixture">The data set is the fixture's, not the scenario's: the scenario leaves it on the host.</param>
    internal sealed record Made(string Name, string? Description, string? FirstPart, bool Fixture);
}
