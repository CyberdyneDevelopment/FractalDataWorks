using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>A schedule: it has to exist.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WaitEvaluationOwnerKinds), "Schedule")]
public sealed class ScheduleWaitEvaluationOwnerKind : WaitEvaluationOwnerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleWaitEvaluationOwnerKind"/> class.</summary>
    public ScheduleWaitEvaluationOwnerKind()
        : base(WaitEvaluationOwners.Schedule)
    {
    }

    /// <inheritdoc />
    public override bool OwnerExists(string owner, IReadOnlyDictionary<string, WaitEvaluationLayer> pipelines, IReadOnlyDictionary<string, WaitEvaluationLayer> schedules) => schedules.ContainsKey(owner);

    /// <inheritdoc />
    /// <remarks>The schedule the request carries, with the runs it started in the run's tenant that wait; its name and its Id come from the trigger that read it, and a request
    /// that carries either without the other cannot be judged as a schedule.</remarks>
    public override IGenericResult<RunQueue> Queue(PipelineExecutionRequest request, Guid tenantId, IReadOnlyList<PipelineRunIdentity> waiting, DateTimeOffset at, ILogger logger)
    {
        if (request.ScheduleName is not { } schedule || request.ScheduleId is not { } scheduleId)
        {
            return GenericResult<RunQueue>.Failure(WaitEvaluationLog.HoldScheduleIdMissing(logger, request.PipelineName, request.ScheduleName ?? string.Empty));
        }

        return GenericResult<RunQueue>.Success(new RunQueue(
            EvaluationSubjectKinds.ByName(Name), scheduleId, schedule, tenantId, at, waiting.Count(run => run.TenantId == tenantId && run.ScheduleId == scheduleId)));
    }
}
