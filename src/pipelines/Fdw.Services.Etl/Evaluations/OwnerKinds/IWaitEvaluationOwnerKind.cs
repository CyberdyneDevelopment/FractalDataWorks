using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>A kind of owner a wait evaluation level can have: the server, a pipeline or a schedule.</summary>
[ReturnsResultCodeRange(20000, 39999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IWaitEvaluationOwnerKind : ITypeOption<int, WaitEvaluationOwnerKindBase>
{
    /// <summary>Tells whether the owner a stored level names exists.</summary>
    /// <param name="owner">The owner's name.</param>
    /// <param name="pipelines">The levels of the pipelines that exist, by name.</param>
    /// <param name="schedules">The levels of the schedules that exist, by name.</param>
    /// <returns><c>true</c> when the owner exists, or when this kind has no owner to find.</returns>
    bool OwnerExists(string owner, IReadOnlyDictionary<string, WaitEvaluationLayer> pipelines, IReadOnlyDictionary<string, WaitEvaluationLayer> schedules);

    /// <summary>
    /// Builds the subject a run is judged as at admission when the level that holds is of this kind (FDW-9495): the owner, and the runs of it that wait.
    /// </summary>
    /// <param name="request">The run that arrives.</param>
    /// <param name="tenantId">The run's tenant, the tenant the subject belongs to.</param>
    /// <param name="waiting">The runs waiting to start.</param>
    /// <param name="at">When the subject is judged.</param>
    /// <param name="logger">The logger a run that cannot be judged as this kind is logged to.</param>
    /// <returns>The subject; a failure when the run does not carry what this kind needs.</returns>
    Result<RunQueue> Queue(PipelineExecutionRequest request, Guid tenantId, IReadOnlyList<PipelineRunIdentity> waiting, DateTimeOffset at, ILogger logger);
}
