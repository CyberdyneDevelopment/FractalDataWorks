using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Etl.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// What looking up the transformer chains of a pipeline request's field mappings found: the id of every Transformation a
/// chain names, and every problem with a chain.
/// </summary>
/// <param name="Ids">The id of each Transformation the request names, by its name (case-insensitive).</param>
/// <param name="Problems">The problems found, each placed on its stage; empty when every chain can be saved.</param>
public sealed record StageChains(IReadOnlyDictionary<string, Guid> Ids, IReadOnlyList<PipelineProblem> Problems)
{
    /// <summary>
    /// Gets the lookup of a request that states no chain: nothing is named, so nothing is resolved and nothing is wrong.
    /// </summary>
    public static StageChains None { get; } = new(new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase), []);

    /// <summary>
    /// Gets the refusal that saving a request with these problems answers with: the coded invalid-step failure naming the
    /// first problem's stage and reason, or a success when no chain has a problem.
    /// </summary>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The failure, or a success when there is nothing to refuse.</returns>
    [ReturnsResultCodes(20001)]
    public Result Refusal(ILogger logger)
    {
        if (Problems.Count == 0)
        {
            return Result.Succeeded();
        }

        var first = Problems[0];
        return Failure.From(EtlResultCodes.ByName("InvalidPipelineStep"), logger, first.StagePath is null
                ? ResultDetails.Create("StepName", first.Stage, "Reason", first.Reason)
                : ResultDetails.Create("StepName", first.Stage, "Reason", first.Reason, PipelineStagePath.DetailKey, PipelineStagePath.Join([.. first.StagePath])));
    }
}
