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

/// <summary>Base class for the kinds of owner a wait evaluation level can have.</summary>
public abstract class WaitEvaluationOwnerKindBase : TypeOptionBase<WaitEvaluationOwnerKindBase>, IWaitEvaluationOwnerKind
{
    /// <summary>Initializes a new instance of the <see cref="WaitEvaluationOwnerKindBase"/> class.</summary>
    /// <param name="name">The option name, the word a stored level names its owner's kind by.</param>
    protected WaitEvaluationOwnerKindBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public abstract bool OwnerExists(string owner, IReadOnlyDictionary<string, WaitEvaluationLayer> pipelines, IReadOnlyDictionary<string, WaitEvaluationLayer> schedules);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result<RunQueue> Queue(PipelineExecutionRequest request, Guid tenantId, IReadOnlyList<PipelineRunIdentity> waiting, DateTimeOffset at, ILogger logger);
}
