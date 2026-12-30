using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>A pipeline's and a component's evaluations are changed by who may change the pipeline (FDW-11040).</summary>
public sealed class PipelineEvaluationChangeRight : IEvaluationSubjectChangeRight
{
    private const string PipelineKind = "Pipeline";
    private const string ComponentKind = "Component";

    private readonly IPipelineConfigurationProvider _pipelines;
    private readonly IPipelineChangeRight _changeRight;
    private readonly ILogger<PipelineEvaluationChangeRight> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineEvaluationChangeRight"/> class.</summary>
    /// <param name="pipelines">Reads the pipelines.</param>
    /// <param name="changeRight">Judges the right.</param>
    /// <param name="logger">The logger.</param>
    public PipelineEvaluationChangeRight(
        IPipelineConfigurationProvider pipelines, IPipelineChangeRight changeRight, ILogger<PipelineEvaluationChangeRight>? logger = null)
    {
        _pipelines = pipelines;
        _changeRight = changeRight;
        _logger = logger ?? NullLogger<PipelineEvaluationChangeRight>.Instance;
    }

    /// <inheritdoc />
    public bool Judges(IEvaluationSubjectKind kind)
        => string.Equals(kind.Name, PipelineKind, StringComparison.Ordinal) || string.Equals(kind.Name, ComponentKind, StringComparison.Ordinal);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> Exists(IEvaluationSubjectKind kind, Guid subjectId, CancellationToken cancellationToken = default)
    {
        var read = await _pipelines.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var pipelines) || pipelines is null
            ? read.PassUp<bool>()
            : Result<bool>.Succeeded(pipelines.Any(pipeline => IsOrHolds(pipeline, kind, subjectId)));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MayChange(IEvaluationSubjectKind kind, Guid subjectId, CancellationToken cancellationToken = default)
    {
        var read = await _pipelines.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var pipelines) || pipelines is null) return read.PassUp();

        var subject = pipelines.FirstOrDefault(pipeline => IsOrHolds(pipeline, kind, subjectId));
        return subject is null
            ? Failure.From(PipelineEvaluationRightLog<PipelineEvaluationChangeRight>.SubjectNotSeen(_logger, kind.Name, subjectId))
            : await _changeRight.MayChange(subject.Id, subject.Name, [subject.Implementation], cancellationToken).ConfigureAwait(false);
    }

    // Whether the pipeline is the subject, or holds it as a component.
    private static bool IsOrHolds(IPipelineImplementationConfiguration pipeline, IEvaluationSubjectKind kind, Guid subjectId)
        => string.Equals(kind.Name, ComponentKind, StringComparison.Ordinal)
            ? pipeline is IGraphPipelineConfiguration graph && graph.Components.Any(held => held.Id == subjectId)
            : pipeline.Id == subjectId;
}
