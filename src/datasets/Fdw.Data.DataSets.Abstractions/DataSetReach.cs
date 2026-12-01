using System.Collections.Generic;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// What a run reads, or writes, through one data set, as the data set's kind states it (FDW-8269): the data sets, data stores and containers a run
/// reaches through it, in the shapes the start of a run already judges, or that a run does not read or write it at all.
/// </summary>
/// <remarks>
/// <para>
/// Why the kind states it: what a read uses differs by kind (a source's data store, what a Graph's components name, a Variation's base), and the start
/// of a run must judge what the read uses. A kind states it once, here, and the start never asks which kind it holds.
/// </para>
/// <para>
/// Each data store reached is judged with the connection that serves it. A source that states no data store cannot be read, and is listed in
/// <see cref="SourcesWithoutStore"/> so the start refuses it by its own code.
/// </para>
/// </remarks>
/// <param name="RunUsesIt">False when a run cannot read or write the data set at all; <see cref="Reason"/> says why.</param>
/// <param name="Reason">Why a run does not use the data set; empty when it does.</param>
/// <param name="DataSets">The data sets read through it, each judged as a data set in turn.</param>
/// <param name="DataStores">The data stores read or written through it without a container (a source's store, a component that selects from a store).</param>
/// <param name="Containers">The containers read or written through it.</param>
/// <param name="SourcesWithoutStore">The sources that state no data store, which no read can use.</param>
public sealed record DataSetReach(
    bool RunUsesIt,
    string Reason,
    IReadOnlyList<string> DataSets,
    IReadOnlyList<string> DataStores,
    IReadOnlyList<DataSetReachedContainer> Containers,
    IReadOnlyList<string> SourcesWithoutStore)
{
    /// <summary>What a run reaches through a data set it uses.</summary>
    /// <param name="dataSets">The data sets read through it.</param>
    /// <param name="dataStores">The data stores reached without a container.</param>
    /// <param name="containers">The containers reached.</param>
    /// <param name="sourcesWithoutStore">The sources that state no data store.</param>
    /// <returns>The reach.</returns>
    public static DataSetReach Of(
        IReadOnlyList<string> dataSets, IReadOnlyList<string> dataStores, IReadOnlyList<DataSetReachedContainer> containers, IReadOnlyList<string> sourcesWithoutStore)
        => new(true, string.Empty, dataSets, dataStores, containers, sourcesWithoutStore);

    /// <summary>A data set a run does not read, or does not write, and why.</summary>
    /// <param name="reason">Why, in words a person reading the refusal understands.</param>
    /// <returns>The reach of a data set a run does not use.</returns>
    public static DataSetReach NotRun(string reason) => new(false, reason, [], [], [], []);
}
