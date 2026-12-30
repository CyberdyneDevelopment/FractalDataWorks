using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Fdw.Services.LanguageModels.Abstractions;

/// <summary>
/// A tool offered to a model. It states who runs it: the host (which then answers the call with a tool result) or the provider
/// (which runs it itself and reports its activity). The two are made by the factory methods, so a definition is never half of each.
/// </summary>
/// <remarks>
/// A tool the provider runs carries its settings (for an image, say, its size, quality, format or background) by name, and the request carries the
/// definition to the provider's adapter, which writes each setting it has a form for into the call. The names and values are the consumer's and its
/// adapter's; this contract holds them and reads none.
/// </remarks>
public sealed class LanguageModelToolDefinition
{
    private static readonly IReadOnlyDictionary<string, string> NoSettings =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(StringComparer.Ordinal));

    private LanguageModelToolDefinition(
        string name, string description, string? inputSchema, IToolExecutor executor, IHostedToolKind? hostedKind, IReadOnlyDictionary<string, string> settings)
    {
        Name = name;
        Description = description;
        InputSchema = inputSchema;
        Executor = executor;
        HostedKind = hostedKind;
        Settings = settings;
    }

    /// <summary>Gets the name the model calls the tool by.</summary>
    public string Name { get; }

    /// <summary>Gets what the tool is for, in words the model reads.</summary>
    public string Description { get; }

    /// <summary>Gets the JSON schema of the tool's input, or <see langword="null"/> for a tool the provider runs.</summary>
    public string? InputSchema { get; }

    /// <summary>Gets who runs the tool.</summary>
    public IToolExecutor Executor { get; }

    /// <summary>Gets the kind of hosted tool this is, or <see langword="null"/> for a tool the host runs.</summary>
    public IHostedToolKind? HostedKind { get; }

    /// <summary>
    /// Gets the settings of a tool the provider runs, by name (compared by ordinal), for the adapter to write into the call; empty for a tool the host runs
    /// and for a provider tool offered with none, in which case the provider's own defaults apply.
    /// </summary>
    public IReadOnlyDictionary<string, string> Settings { get; }

    /// <summary>Makes the definition of a tool the host runs.</summary>
    /// <param name="name">The name the model calls the tool by.</param>
    /// <param name="description">What the tool is for, in words the model reads.</param>
    /// <param name="inputSchema">The JSON schema of the tool's input.</param>
    /// <returns>The definition.</returns>
    public static LanguageModelToolDefinition RunByHost(string name, string description, string inputSchema)
        => new LanguageModelToolDefinition(
            name,
            description,
            inputSchema,
            ToolExecutors.ByName("Host"),
            null,
            NoSettings);

    /// <summary>Makes the definition of a tool the provider runs itself, with no settings: the provider's own defaults apply.</summary>
    /// <param name="hostedKind">The kind of hosted tool.</param>
    /// <returns>The definition. Its name and description are the kind's.</returns>
    public static LanguageModelToolDefinition RunByProvider(IHostedToolKind hostedKind)
        => RunByProvider(hostedKind, NoSettings);

    /// <summary>Makes the definition of a tool the provider runs itself, with the settings the call carries.</summary>
    /// <param name="hostedKind">The kind of hosted tool.</param>
    /// <param name="settings">
    /// The settings of the tool, by name. They are copied, so a later change to the dictionary passed does not reach the definition.
    /// </param>
    /// <returns>The definition. Its name and description are the kind's.</returns>
    public static LanguageModelToolDefinition RunByProvider(IHostedToolKind hostedKind, IReadOnlyDictionary<string, string> settings)
    {
        var copied = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var setting in settings)
            copied[setting.Key] = setting.Value;

        return new LanguageModelToolDefinition(
            hostedKind.Name,
            hostedKind.Name,
            null,
            ToolExecutors.ByName("Provider"),
            hostedKind,
            new ReadOnlyDictionary<string, string>(copied));
    }
}
