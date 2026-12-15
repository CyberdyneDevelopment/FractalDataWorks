using System;
using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What one configuration list search scenario made, so later steps ask for it and the hook removes it.</summary>
internal sealed class ConfigurationListState
{
    /// <summary>The things the scenario created, by the word the scenario calls each one.</summary>
    internal Dictionary<string, Made> Things { get; } = new(StringComparer.Ordinal);

    /// <summary>The policies the scenario made for the rules of its evaluations to fire (FDW-9493), removed after the evaluations.</summary>
    internal List<Guid> Policies { get; } = [];

    /// <summary>The fixture tag's links the scenario made, as the tagged kind and the thing's id, removed after it (FDW-8294).</summary>
    internal List<(string Kind, string Id)> TagLinks { get; } = [];

    /// <summary>The fixture tag's links the scenario took off a fixture thing, put back after it (FDW-8294).</summary>
    internal List<(string Kind, string Id)> TagLinksToRestore { get; } = [];

    /// <summary>The kind of the thing the fixture broke, and its name; null until a step asks for it.</summary>
    internal Made? Broken { get; set; }

    /// <summary>The thing the scenario calls <paramref name="alias"/>.</summary>
    internal Made Thing(string alias) => Things.TryGetValue(alias, out var made)
        ? made
        : throw new InvalidOperationException($"The scenario asks for '{alias}' before it created it.");

    /// <summary>A thing the scenario knows: its kind, its name, the description it was given and, for a description of two parts, its first part.</summary>
    internal sealed record Made(string Kind, string Name, string? Description, string? FirstPart);
}
