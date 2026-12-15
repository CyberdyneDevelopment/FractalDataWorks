using System;
using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What one domain list scenario made, so later steps ask for it and the hook removes it.</summary>
internal sealed class DomainListState
{
    /// <summary>The things the scenario made, by the word the scenario calls each one.</summary>
    internal Dictionary<string, DomainThing> Things { get; } = new(StringComparer.Ordinal);

    /// <summary>The names of the pipelines made for the webhooks of the scenario to start.</summary>
    internal List<string> StartedPipelines { get; } = [];

    /// <summary>The tag links the scenario added: the kind and the thing's identity.</summary>
    internal List<(string Kind, string ThingId)> TagLinks { get; } = [];

    /// <summary>The thing the fixture prepared that the scenario asks about; null until a step asks for one.</summary>
    internal string? FixtureName { get; set; }

    /// <summary>The list the last search asked.</summary>
    internal DomainList? Searched { get; set; }

    /// <summary>The stored name of the fixture thing a scenario searches by, which a list may show by another value (FDW-8147).</summary>
    internal string? FixtureStoredName { get; set; }

    /// <summary>The word of a description the last search asked for.</summary>
    internal string? SearchedWord { get; set; }

    internal string StoredName => FixtureStoredName
        ?? throw new InvalidOperationException("The scenario searches by a fixture thing's stored name before the step that reads which thing it is.");

    internal string Word => SearchedWord
        ?? throw new InvalidOperationException("The scenario reads the searched word before a step that searched for one.");

    /// <summary>The thing the scenario calls <paramref name="alias"/>.</summary>
    internal DomainThing Thing(string alias) => Things.TryGetValue(alias, out var thing)
        ? thing
        : throw new InvalidOperationException($"The scenario asks for the thing '{alias}' before it made it.");

    /// <summary>The thing the fixture prepared.</summary>
    internal string Fixture => FixtureName
        ?? throw new InvalidOperationException("The scenario asks for a fixture thing before the step that reads which one it is.");
}
