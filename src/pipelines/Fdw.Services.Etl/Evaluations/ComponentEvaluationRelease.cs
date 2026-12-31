using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>A component that a pipeline no longer holds, by an update or by the pipeline's delete, has its evaluations released (FDW-8120).</summary>
public sealed class ComponentEvaluationRelease : IPipelineChildRemovalRelease
{
    private readonly IEvaluationSubjectRelease _links;

    /// <summary>Initializes a new instance of the <see cref="ComponentEvaluationRelease"/> class.</summary>
    /// <param name="links">Releases the evaluation links of removed subjects.</param>
    public ComponentEvaluationRelease(IEvaluationSubjectRelease links)
    {
        _links = links;
    }

    /// <inheritdoc />
    public Type ChildType => typeof(PipelineComponentConfiguration);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Release(IReadOnlyCollection<Guid> childIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default) =>
        _links.Release(EvaluationSubjectKinds.ByName("Component"), childIds, unit, cancellationToken);
}
