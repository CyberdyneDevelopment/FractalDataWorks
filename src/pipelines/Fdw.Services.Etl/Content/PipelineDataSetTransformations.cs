using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Content;

/// <summary>The stored transformations that reading data sets applies: those of their graph stages, and of the data sets under them (FDW-11040).</summary>
internal static class PipelineDataSetTransformations
{
    // A reference a run fills in: the stored graph does not say which data set it is.
    private const string RunValueMarker = "{{";

    /// <summary>Gets the ids of the transformations.</summary>
    /// <typeparam name="T">The class that logs.</typeparam>
    /// <param name="dataSets">Reads the data sets.</param>
    /// <param name="names">The data sets a pipeline reads or writes.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The ids, or the failure of a read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<Guid>>> Read<T>(
        IDataSetConfigurationProvider dataSets, IEnumerable<string> names, ILogger<T> logger, CancellationToken cancellationToken = default)
    {
        var waiting = new Queue<string>(names.Where(name => !name.Contains(RunValueMarker, StringComparison.Ordinal)));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new List<Guid>();
        while (waiting.TryDequeue(out var name))
        {
            if (!seen.Add(name))
            {
                continue;
            }

            var read = (await dataSets.Get(name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
                .NoValueWhenMissing();
            if (!read.HasSucceeded(out var dataSet))
            {
                return read.PassUp<IReadOnlyList<Guid>>();
            }

            // A data set that is not there applies nothing; the run that names it fails on its own.
            if (dataSet is null)
            {
                continue;
            }

            var taken = Take(dataSet, ids, waiting, logger);
            if (!taken.IsSuccess)
            {
                return taken.PassUp<IReadOnlyList<Guid>>();
            }
        }

        return Result<IReadOnlyList<Guid>>.Succeeded(ids);
    }

    // What one data set applies itself, and the data sets its kind says it reads.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result Take<T>(IDataSetImplementationConfiguration dataSet, List<Guid> ids, Queue<string> waiting, ILogger<T> logger)
    {
        var kind = DataSetTypes.ByName(dataSet.Implementation);
        if (ReferenceEquals(kind, DataSetTypes.NotFound))
        {
            return Failure.From(PipelineContentLog<T>.DataSetKindNotHeld(logger, dataSet.Name, dataSet.Implementation));
        }

        if (dataSet is IGraphDataSetConfiguration graph)
        {
            ids.AddRange(graph.Components.SelectMany(component => component.Stages).Select(stage => stage.ComputeTransformationId).OfType<Guid>());
        }

        var reach = kind.Reads(dataSet, logger);
        if (!reach.HasSucceeded(out var under) || under is null)
        {
            return reach.PassUp();
        }

        foreach (var name in under.DataSets)
        {
            waiting.Enqueue(name);
        }

        return Result.Succeeded();
    }
}
