using System;
using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What one description search scenario of the data store, container and data view lists made, so later steps ask for it and the hook removes it.</summary>
internal sealed class ListSearchState
{
    /// <summary>The things the scenario calls by a word, each with the name its list shows.</summary>
    internal Dictionary<string, ListSearchThing> Things { get; } = new(StringComparer.Ordinal);

    /// <summary>The data stores the scenario created, by name.</summary>
    internal List<string> Stores { get; } = [];

    /// <summary>The data views the scenario created, by name, in the order it made them: a view made from another comes after it.</summary>
    internal List<string> Views { get; } = [];

    /// <summary>The data sets the scenario created for its data views, by name.</summary>
    internal List<string> DataSets { get; } = [];

    /// <summary>The identifier of the data set the scenario's data views show; null until the first view is made.</summary>
    internal string? SubjectDataSetId { get; set; }

    /// <summary>The tag the scenario made; null until it has.</summary>
    internal string? Tag { get; set; }

    /// <summary>The name of the thing whose description the fixture broke; null until a step asks for it.</summary>
    internal string? Broken { get; set; }

    /// <summary>The name of the child of the broken data view; null until a step asks for it.</summary>
    internal string? BrokenChild { get; set; }

    /// <summary>The thing the scenario calls <paramref name="alias"/>.</summary>
    internal ListSearchThing Thing(string alias) => Things.TryGetValue(alias, out var thing)
        ? thing
        : throw new InvalidOperationException($"The scenario asks for '{alias}' before it made it.");
}
