using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Etl.Graphs.Building;
using Fdw.Services.Etl.Graphs.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs;

/// <summary>
/// The semantic check of a graph's SQL steps (FDW-5457): a save refuses what the check can prove wrong, and warns of what it cannot judge.
/// </summary>
/// <remarks>
/// <para>
/// A table is looked for in the catalogs of the step's data store and of the other data stores of its connection (FDW-9967), since several stores may divide
/// one database between them.
/// </para>
/// <para>
/// Refused: a script that does not parse in its data store's language (DATA-21440), a table no catalog of the connection holds (DATA-21441), a table
/// named with no schema that more than one schema holds (DATA-21442), and a data store that cannot be read (DATA-21443).
/// </para>
/// <para>
/// Warned, and saved as before: a data store whose kind has no script reader on this host (DATA-21444), names in another database or server, which are
/// legal references the catalog cannot hold (DATA-21445), and a data store with no cataloged containers, whose tables cannot be checked until it is
/// discovered (DATA-21449). A name with a part given at run time, and every name of a script whose data store is a parameter, are judged when the step
/// runs, and only logged. A table the script creates itself need not exist yet. A procedure the script runs and a table-valued function it reads are
/// neither checked nor drawn.
/// </para>
/// <para>
/// Why a check apart from the shape check: what a script names is judged against the data store's catalog, so the routes that save and validate a
/// graph read the store and pass the reader in, as <see cref="DestinationGuidColumns"/> does for data set fields. Each finding is its own coded
/// message, placed on the step's script setting.
/// </para>
/// </remarks>
public static class GraphScriptProblems
{
    private const string ScriptSetting = "script";

    /// <summary>Judges every SQL step of a graph.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="graph">The graph.</param>
    /// <param name="dataStore">Reads a data store by name, with its paths and containers.</param>
    /// <param name="logger">The logger the refusals and warnings are written to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The problems a save is refused for and the warnings, each placed on the script setting of its step.</returns>
    public static Task<GraphFindings> Judge<TOwner>(
        GraphPipelineConfiguration graph,
        Func<string, CancellationToken, Task<Result<IDataStoreImplementationConfiguration>>> dataStore,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
        => Judge(graph, dataStore, NoOtherStores, logger, cancellationToken);

    /// <summary>Judges every SQL step of a graph, looking for a script's tables in every data store of the step's connection (FDW-9967).</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="graph">The graph.</param>
    /// <param name="dataStore">Reads a data store by name, with its paths and containers.</param>
    /// <param name="connectionStores">Reads the other data stores of a data store's connection, each with its paths and containers.</param>
    /// <param name="logger">The logger the refusals and warnings are written to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The problems a save is refused for and the warnings, each placed on the script setting of its step.</returns>
    public static async Task<GraphFindings> Judge<TOwner>(
        GraphPipelineConfiguration graph,
        Func<string, CancellationToken, Task<Result<IDataStoreImplementationConfiguration>>> dataStore,
        Func<IDataStoreImplementationConfiguration, CancellationToken, Task<Result<IReadOnlyList<IDataStoreImplementationConfiguration>>>> connectionStores,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var problems = new List<GraphProblem>();
        var warnings = new List<GraphProblem>();
        foreach (var script in GraphScripts.Held(graph))
        {
            await JudgeStep(script, dataStore, connectionStores, new GraphFindingLists(problems, warnings), logger, cancellationToken).ConfigureAwait(false);
        }

        return new GraphFindings(problems, warnings);
    }

    // A caller that reads one data store at a time judges a script against that store's catalog alone.
    [ReturnsResultCodes]
    private static Task<Result<IReadOnlyList<IDataStoreImplementationConfiguration>>> NoOtherStores(
        IDataStoreImplementationConfiguration store, CancellationToken cancellationToken)
        => Task.FromResult(Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([]));

    private static async Task JudgeStep<TOwner>(
        GraphScript script,
        Func<string, CancellationToken, Task<Result<IDataStoreImplementationConfiguration>>> dataStore,
        Func<IDataStoreImplementationConfiguration, CancellationToken, Task<Result<IReadOnlyList<IDataStoreImplementationConfiguration>>>> connectionStores,
        GraphFindingLists findings,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        if (VariableText.Names(script.DataStore).Count > 0)
        {
            GraphScriptLog<TOwner>.ScriptStoreAtRunTime(logger, script.Component, script.DataStore);
            return;
        }

        var store = await dataStore(script.DataStore, cancellationToken).ConfigureAwait(false);
        ThrowIfCancelled(store.WithoutValue(), cancellationToken);
        if (!store.HasSucceeded(out var storeValue) || storeValue is null)
        {
            findings.Problems.Add(StoreNotRead(script, store.PassUp(), logger));
            return;
        }

        if (ReferenceEquals(ScriptReaders.ByName(storeValue.Implementation), ScriptReaders.NotFound))
        {
            findings.Warnings.Add(Finding(script, GraphScriptLog<TOwner>.ScriptLanguageNotRead(logger, script.Component, script.DataStore, storeValue.Implementation)));
            return;
        }

        var reading = GraphScriptReading.Read(script, storeValue, logger);
        if (!reading.HasSucceeded(out var readingValue) || readingValue is null)
        {
            findings.Problems.Add(Refused(script, reading.PassUp()));
            return;
        }

        var named = Names(script, storeValue, readingValue, findings, logger);
        if (named.Count == 0)
        {
            return;
        }

        var siblings = await connectionStores(storeValue, cancellationToken).ConfigureAwait(false);
        ThrowIfCancelled(siblings.WithoutValue(), cancellationToken);
        if (!siblings.HasSucceeded(out var siblingsValue) || siblingsValue is null)
        {
            findings.Problems.Add(StoreNotRead(script, siblings.PassUp(), logger));
            return;
        }

        List<IDataStoreImplementationConfiguration> stores = [storeValue, .. siblingsValue];
        if (!stores.Any(held => held.Paths.Any(path => path.Containers.Count > 0)))
        {
            findings.Warnings.Add(Finding(script, GraphScriptLog<TOwner>.ScriptStoreNotCatalogued(logger, script.DataStore, script.Component)));
            return;
        }

        foreach (var name in named)
        {
            Catalogued(script, stores, name, findings, logger);
        }
    }

    // The tables the script reads and writes that a catalog is asked about, after the names that are warned of or left to the run.
    private static List<ScriptObjectName> Names<TOwner>(GraphScript script, IDataStoreImplementationConfiguration store, ScriptReading reading, GraphFindingLists findings, ILogger<TOwner> logger)
    {
        if (reading.OutsideStore.Count > 0)
        {
            findings.Warnings.Add(Finding(script, GraphScriptLog<TOwner>.ScriptNamesOutsideStore(logger, script.Component, Quoted(reading.OutsideStore), script.DataStore)));
        }

        if (reading.RunTimeNamed.Count > 0)
        {
            GraphScriptLog<TOwner>.ScriptNamesAtRunTime(logger, script.Component, script.DataStore, Quoted(reading.RunTimeNamed));
        }

        // A table in a working area exists only while the pipeline runs, so the catalog is not asked about it (FDW-6393): it is judged by its schema name alone, as lineage does.
        return reading.Reads.Concat(reading.Writes)
            .Where(name => !Created(reading, name) && !WorkingAreas.Contains(store, name.Path))
            .DistinctBy(name => name.Display, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void Catalogued<TOwner>(GraphScript script, List<IDataStoreImplementationConfiguration> stores, ScriptObjectName name, GraphFindingLists findings, ILogger<TOwner> logger)
    {
        var paths = ScriptObjectContainers.PathsHolding(stores, name);
        if (paths.Count == 0)
        {
            findings.Problems.Add(Finding(script, GraphScriptLog<TOwner>.ScriptObjectMissing(logger, script.Component, name.Display, script.DataStore)));
        }
        else if (paths.Count > 1)
        {
            findings.Problems.Add(Finding(script, GraphScriptLog<TOwner>.ScriptObjectAmbiguous(logger, script.Component, name.Name, script.DataStore, Quoted(paths))));
        }
    }

    // A table the script creates is judged by the script itself: a name with no path matches one created in any path, and the other way.
    private static bool Created(ScriptReading reading, ScriptObjectName name)
        => reading.Creates.Any(created => string.Equals(created.Name, name.Name, StringComparison.OrdinalIgnoreCase)
            && (created.Path is null || name.Path is null || string.Equals(created.Path, name.Path, StringComparison.OrdinalIgnoreCase)));

    private static string Quoted(IEnumerable<string> names) => string.Join(", ", names.Select(name => $"'{name}'"));

    // A cancelled read is not a finding.
    private static void ThrowIfCancelled(Result read, CancellationToken cancellationToken)
    {
        if (read.IsCancelled)
        {
            throw new OperationCanceledException(read.CurrentMessage, new UnsuccessfulResultException(read), cancellationToken);
        }
    }

    private static GraphProblem StoreNotRead<TOwner>(GraphScript script, Result refusal, ILogger<TOwner> logger)
        => Finding(script, GraphScriptLog<TOwner>.ScriptStoreNotRead(logger, script.Component, script.DataStore, string.Concat(refusal.CurrentMessage)));

    private static GraphProblem Refused(GraphScript script, Result refusal)
        => new(["components", script.Component, "settings", ScriptSetting], string.Concat(refusal.CurrentMessage));

    private static GraphProblem Finding(GraphScript script, IGenericMessage message)
        => new(["components", script.Component, "settings", ScriptSetting], message.Message);
}
