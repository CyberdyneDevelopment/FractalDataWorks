using System;
using System.Linq;
using Fdw.Data.DataSets.Abstractions;

namespace Fdw.Data.DataSets;

/// <summary>
/// What a run reaches through the sources of a data set (FDW-8247, FDW-8269): each source's data store, judged with the connection that serves it.
/// </summary>
/// <remarks>
/// The kinds that read and write their sources state this: the read takes every source from the data store it states, on that store's connection
/// (Simple, Compound and Federated read the container through its store's <c>ConnectionId</c>), and a load writes a data set's one source the same way
/// (<c>LoadTargetResolver.ForDataSet</c>). A connection name a source also states is used by no read, so it is not part of the reach. A source that
/// states no data store cannot be read, and is listed so the start refuses it.
/// </remarks>
public static class DataSetSourceReach
{
    /// <summary>States what a run reaches through a data set's sources.</summary>
    /// <param name="dataSet">The data set, with its sources.</param>
    /// <returns>Each data store the sources state, once, and the sources that state none.</returns>
    public static DataSetReach Of(IDataSetImplementationConfiguration dataSet) =>
        DataSetReach.Of(
            [],
            [.. dataSet.Sources.Select(source => source.DataStoreName).Where(store => !string.IsNullOrWhiteSpace(store)).Distinct(StringComparer.OrdinalIgnoreCase)],
            [],
            [.. dataSet.Sources.Where(source => string.IsNullOrWhiteSpace(source.DataStoreName)).Select(source => source.SourceName)]);
}
