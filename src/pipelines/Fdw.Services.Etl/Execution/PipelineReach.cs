using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// What a saved pipeline reads and writes for one run, which the roles the run acts with must be able to reach (FDW-1087, FDW-1161,
/// FDW-1891): every data set and every data store container its components and stages use, each as a read or a write.
/// </summary>
/// <remarks>
/// <para>
/// Why this is read from <see cref="GraphPipelineUses"/> and nowhere else: a run is judged for reach when it starts, against the
/// pipeline as it is then stored, so starting it by hand, by a webhook call and by a schedule all answer from the one reading of what
/// the pipeline uses, and the lineage and the data map answer from the same one.
/// </para>
/// <para>
/// Why it takes the run's values: a source may name its data set by a parameter, and what the run reaches is the name it is given, so the
/// components are rendered with the values first, exactly as the run builds them.
/// </para>
/// <para>
/// A pipeline read as a record alone has no steps and so reaches nothing; the caller reads it whole.
/// </para>
/// </remarks>
/// <param name="PipelineName">The pipeline's name.</param>
/// <param name="DataSets">The data sets it reads or writes, each once.</param>
/// <param name="Containers">The data store containers it reads or writes, each once.</param>
public sealed record PipelineReach(
    string PipelineName,
    IReadOnlyList<ReachedDataSet> DataSets,
    IReadOnlyList<ReachedContainer> Containers)
{
    /// <summary>Gets the pipeline's id: the principal of a run that acts as no person.</summary>
    public Guid PipelineId { get; init; }

    /// <summary>Gets the stage containers the run's loads write beside their targets (FDW-8482).</summary>
    public IReadOnlyList<PipelineStageUse> Stages { get; init; } = [];

    /// <summary>Gets the data stores maintenance steps work on as a whole, each once (FDW-10466). A purge is in <see cref="Containers"/>.</summary>
    public IReadOnlyList<string> MaintainedStores { get; init; } = [];

    /// <summary>Reads what a pipeline reads and writes for a run given these values.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="graph">The pipeline, read whole.</param>
    /// <param name="parameters">The run's typed values by parameter name.</param>
    /// <param name="logger">The logger the failures are written to.</param>
    /// <returns>The pipeline's reach, or the failure that names the parameter the run was not given, or that says the pipeline is a template.</returns>
    [ReturnsResultCodes(20005, 20966, 21010, 91010, 90002)]
    [ReturnsResultCodeRange(20968, 20969)]
    public static Result<PipelineReach> Of<TOwner>(GraphPipelineConfiguration graph, IReadOnlyDictionary<string, object?> parameters, ILogger<TOwner> logger)
    {
        // Why here: a trigger and a schedule's firing both judge what a run reaches before they queue it, so a template is refused once, for both (FDW-3379).
        if (graph.IsTemplate)
        {
            return Failure.From(EtlResultCodes.ByName("PipelineIsTemplate"), logger, ResultDetails.Create("PipelineName", graph.Name));
        }

        var found = GraphPipelineUses.Of(graph, parameters, logger);
        if (!found.HasSucceeded(out var foundValue) || foundValue is null)
        {
            return found.PassUp<PipelineReach>();
        }

        var stages = GraphPipelineStages.Of(graph, parameters, logger);
        if (!stages.HasSucceeded(out var stagesValue) || stagesValue is null)
        {
            return stages.PassUp<PipelineReach>();
        }

        var uses = foundValue;
        return Result<PipelineReach>.Succeeded(new PipelineReach(
            graph.Name,
            [.. uses.Where(use => string.Equals(use.Kind, PipelineUseKinds.DataSet, StringComparison.Ordinal))
                .Select(use => new ReachedDataSet(use.Name, Writes(use)))
                .Distinct()],
            [.. uses.Where(use => string.Equals(use.Kind, PipelineUseKinds.Container, StringComparison.Ordinal))
                .Select(use => new ReachedContainer(use.Parents[0], use.Parents.Count > 1 ? use.Parents[1] : string.Empty, use.Name, Writes(use)) { Maintains = use.Maintains })
                .Distinct()])
        {
            PipelineId = graph.Id,
            Stages = stagesValue,
            MaintainedStores = [.. uses.Where(use => use.Maintains && string.Equals(use.Kind, PipelineUseKinds.DataStore, StringComparison.Ordinal))
                .Select(use => use.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)],
        });
    }

    private static bool Writes(PipelineUse use) => string.Equals(use.Relation, PipelineUseRelations.Writes, StringComparison.Ordinal);
}
