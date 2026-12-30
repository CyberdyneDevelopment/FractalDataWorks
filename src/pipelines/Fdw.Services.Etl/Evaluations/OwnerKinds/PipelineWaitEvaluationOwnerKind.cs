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

/// <summary>A pipeline: it has to exist.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WaitEvaluationOwnerKinds), "Pipeline")]
public sealed class PipelineWaitEvaluationOwnerKind : WaitEvaluationOwnerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineWaitEvaluationOwnerKind"/> class.</summary>
    public PipelineWaitEvaluationOwnerKind()
        : base(WaitEvaluationOwners.Pipeline)
    {
    }

    /// <inheritdoc />
    public override bool OwnerExists(string owner, IReadOnlyDictionary<string, WaitEvaluationLayer> pipelines, IReadOnlyDictionary<string, WaitEvaluationLayer> schedules) => pipelines.ContainsKey(owner);

    /// <inheritdoc />
    /// <remarks>The run's pipeline, with the runs of it in the run's tenant that wait.</remarks>
    [ReturnsResultCodes]
    public override Result<RunQueue> Queue(PipelineExecutionRequest request, Guid tenantId, IReadOnlyList<PipelineRunIdentity> waiting, DateTimeOffset at, ILogger logger) => Result<RunQueue>.Succeeded(new RunQueue(
        EvaluationSubjectKinds.ByName(Name), request.PipelineId, request.PipelineName, tenantId, at,
        waiting.Count(run => run.PipelineId == request.PipelineId && run.TenantId == tenantId)));
}
