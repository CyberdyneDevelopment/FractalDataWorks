using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Graphs.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// The containers a SQL step's script reads and writes (FDW-5457), from a parse of the script in its data store's language: the tables it selects
/// from are reads, the tables it inserts into, updates, deletes from, merges into, truncates or selects into are writes.
/// </summary>
/// <remarks>
/// A stored script is read as it is: one that does not parse, or whose data store's kind has no reader on this host, draws no line and is logged,
/// and the rest of the pipeline is drawn as before. The reading's own refusal is not logged here, because it is a refusal only when a graph is
/// saved; here it is the reason the step draws nothing.
/// </remarks>
internal static class LineageScriptEnds
{
    /// <summary>Lists the containers a SQL step's script reads and writes.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="pipelineId">The pipeline the step is in.</param>
    /// <param name="script">The SQL step.</param>
    /// <param name="store">The data store it runs on, read with its paths and containers.</param>
    /// <param name="logger">The logger a script that draws nothing is written to.</param>
    /// <returns>Each container once for each way it is used; none when the script cannot be read.</returns>
    public static List<(PipelineContainerRef Container, bool Reads)> Of<TOwner>(
        Guid pipelineId, GraphScript script, IDataStoreImplementationConfiguration store, ILogger<TOwner> logger)
        => Of(pipelineId, script, store, [], logger);

    /// <summary>Lists the containers a SQL step's script reads and writes, each under the data store of the step's connection that holds it (FDW-9967).</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="pipelineId">The pipeline the step is in.</param>
    /// <param name="script">The SQL step.</param>
    /// <param name="store">The data store it runs on, read with its paths and containers.</param>
    /// <param name="connectionStores">The other data stores of its connection, read with their paths and containers.</param>
    /// <param name="logger">The logger a script that draws nothing is written to.</param>
    /// <returns>Each container once for each way it is used; none when the script cannot be read.</returns>
    public static List<(PipelineContainerRef Container, bool Reads)> Of<TOwner>(
        Guid pipelineId, GraphScript script, IDataStoreImplementationConfiguration store, IReadOnlyList<IDataStoreImplementationConfiguration> connectionStores, ILogger<TOwner> logger)
    {
        var reading = GraphScriptReading.Read(script, store, NullLogger<TOwner>.Instance);
        if (!reading.HasSucceeded(out var readingValue) || readingValue is null)
        {
            // Ended here (FDW-10710): a stored script that cannot be read draws no line, and the rest of the lineage is drawn.
            reading.PassUp().LogAndEnd(reason => GraphScriptLog<TOwner>.ScriptNotDrawn(logger, pipelineId.ToString("D", CultureInfo.InvariantCulture), script.Component, reason.Message));
            return [];
        }

        return
        [
            .. readingValue.Reads.Select(name => (new PipelineContainerRef(StoreOf(script, store, connectionStores, name), name.Path, name.Name), true)),
            .. readingValue.Writes.Select(name => (new PipelineContainerRef(StoreOf(script, store, connectionStores, name), name.Path, name.Name), false)),
        ];
    }

    // The data store a table is drawn under: the step's own when it holds the table; else the first, by name, of the stores of its connection that hold it, when they
    // hold one table of the name; else the step's own, where the end is counted as unresolved as it always was.
    private static string StoreOf(
        GraphScript script, IDataStoreImplementationConfiguration store, IReadOnlyList<IDataStoreImplementationConfiguration> connectionStores, ScriptObjectName name)
    {
        if (ScriptObjectContainers.PathsHolding(store, name).Count > 0 || ScriptObjectContainers.PathsHolding(connectionStores, name).Count != 1)
            return script.DataStore;

        return connectionStores.First(other => ScriptObjectContainers.PathsHolding(other, name).Count > 0).Name;
    }
}
