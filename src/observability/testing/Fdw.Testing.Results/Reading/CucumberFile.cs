using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Fdw.Testing.Results.Reading;

/// <summary>
/// A Cucumber Messages file read whole and indexed by the ids its messages join on (FDW-9685, from TechCom's TC-1559). A scenario's messages
/// need not be next to each other (parallel workers), so nothing is read from one until the last line is in.
/// </summary>
/// <remarks>
/// Public only because each <see cref="MessageKindOptions.CucumberMessageKinds"/> option files its message here; only this package's reader
/// makes one and reads it.
/// </remarks>
public sealed class CucumberFile
{
    internal CucumberFile()
    {
    }

    /// <summary>Gets or sets how many messages the file holds.</summary>
    internal int Lines { get; set; }

    /// <summary>Gets or sets the run's meta message: the formatter and the protocol version.</summary>
    internal JsonElement? Meta { get; set; }

    /// <summary>Gets or sets a value indicating whether the file has its testRunFinished, the one sign that the run was not cut off.</summary>
    internal bool RunFinished { get; set; }

    /// <summary>Gets each feature file that did not parse, with the error.</summary>
    internal List<(string Uri, string Error)> ParseErrors { get; } = [];

    /// <summary>Gets each feature file's parsed document, by its uri.</summary>
    internal Dictionary<string, JsonElement> Documents { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the scenarios (pickles), in the order the file declares them.</summary>
    internal List<JsonElement> Pickles { get; } = [];

    /// <summary>Gets each pickle's test cases, by the pickle's id.</summary>
    internal Dictionary<string, List<JsonElement>> TestCases { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the hooks, by id.</summary>
    internal Dictionary<string, JsonElement> Hooks { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets each test case's attempts (testCaseStarted), by the test case's id.</summary>
    internal Dictionary<string, List<JsonElement>> Attempts { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets each attempt's testCaseFinished, by the attempt's id.</summary>
    internal Dictionary<string, JsonElement> Finished { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets each step's result, by the attempt's id and the step's id.</summary>
    internal Dictionary<(string Attempt, string Step), JsonElement> StepResults { get; } = [];

    /// <summary>Gets the hook each run-level hook start ran, by the start's id.</summary>
    internal Dictionary<string, string> RunHookStarts { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets each run-level hook's result, with the id of its start.</summary>
    internal List<(string Started, JsonElement Result)> RunHookResults { get; } = [];

    /// <summary>Adds a message to the list kept under a key, starting the list at the key's first message.</summary>
    /// <param name="lists">The lists, by key.</param>
    /// <param name="key">The key.</param>
    /// <param name="message">The message.</param>
    internal static void Add(Dictionary<string, List<JsonElement>> lists, string key, JsonElement message)
    {
        if (!lists.TryGetValue(key, out var list))
        {
            list = [];
            lists[key] = list;
        }

        list.Add(message);
    }
}
