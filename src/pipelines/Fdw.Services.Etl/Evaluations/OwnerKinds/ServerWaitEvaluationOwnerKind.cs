using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>The server: it is not a pipeline or a schedule, so there is no owner to find.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WaitEvaluationOwnerKinds), "Server")]
public sealed class ServerWaitEvaluationOwnerKind : WaitEvaluationOwnerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ServerWaitEvaluationOwnerKind"/> class.</summary>
    public ServerWaitEvaluationOwnerKind()
        : base(WaitEvaluationOwners.Server)
    {
    }

    /// <inheritdoc />
    public override bool OwnerExists(string owner, IReadOnlyDictionary<string, WaitEvaluationLayer> pipelines, IReadOnlyDictionary<string, WaitEvaluationLayer> schedules) => true;

    /// <inheritdoc />
    /// <remarks>The server in the run's tenant, whose Id is the tenant's, with every run that waits on the server.</remarks>
    [ReturnsResultCodes]
    public override Result<RunQueue> Queue(PipelineExecutionRequest request, Guid tenantId, IReadOnlyList<PipelineRunIdentity> waiting, DateTimeOffset at, ILogger logger) =>
        Result<RunQueue>.Succeeded(new RunQueue(EvaluationSubjectKinds.ByName(Name), tenantId, Name, tenantId, at, waiting.Count));
}
