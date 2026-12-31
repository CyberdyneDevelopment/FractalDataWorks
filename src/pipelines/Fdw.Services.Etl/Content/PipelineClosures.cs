using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Content;

/// <summary>Reads the closure of a graph pipeline: the pipelines its steps start, by name, and the transformations they and their data sets run, by id.</summary>
public sealed class PipelineClosures : IPipelineClosures
{
    private readonly IPipelineConfigurationProvider _pipelines;
    private readonly ITransformationConfigurationProvider _transformations;
    private readonly IPipelineContentForm _form;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly ILogger<PipelineClosures> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineClosures"/> class.</summary>
    /// <param name="pipelines">Reads the pipelines a step starts.</param>
    /// <param name="transformations">Reads the transformations a step runs.</param>
    /// <param name="form">Fingerprints what was read.</param>
    /// <param name="dataSets">Reads the data sets a pipeline reads or writes.</param>
    /// <param name="logger">The logger.</param>
    public PipelineClosures(
        IPipelineConfigurationProvider pipelines,
        ITransformationConfigurationProvider transformations,
        IPipelineContentForm form,
        IDataSetConfigurationProvider dataSets,
        ILogger<PipelineClosures>? logger = null)
    {
        _pipelines = pipelines;
        _transformations = transformations;
        _form = form;
        _dataSets = dataSets;
        _logger = logger ?? NullLogger<PipelineClosures>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineClosure>> Of(Guid pipelineId, CancellationToken cancellationToken = default)
    {
        var read = await _pipelines.Get(pipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var pipeline) || pipeline is null
            ? read.PassUp<PipelineClosure>()
            : await Of(pipeline, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineClosure>> Of(IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken = default)
    {
        var walk = new Walk();
        walk.Waiting.Enqueue(pipeline);
        walk.Seen.Add(pipeline.Id);
        while (walk.Waiting.Count > 0)
        {
            var taken = await Take(walk, walk.Waiting.Dequeue(), cancellationToken).ConfigureAwait(false);
            if (!taken.IsSuccess)
            {
                return taken.PassUp<PipelineClosure>();
            }
        }

        PipelineContentLog<PipelineClosures>.ClosureRead(_logger, pipeline.Name, walk.Content.Count);
        return Result<PipelineClosure>.Succeeded(new PipelineClosure(walk.Content, walk.Called));
    }

    // One pipeline: its own entry, the transformations it runs, and the pipelines it starts that have not been taken yet.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Take(Walk walk, IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken)
    {
        if (pipeline is not GraphPipelineConfiguration graph)
        {
            return Failure.From(PipelineContentLog<PipelineClosures>.NoGraph(_logger, pipeline.Name, pipeline.Implementation));
        }

        var added = Add(walk, RunContentKinds.Pipeline, graph);
        if (!added.IsSuccess)
        {
            return added;
        }

        var transformed = await TakeTransformations(walk, graph, cancellationToken).ConfigureAwait(false);
        return !transformed.IsSuccess ? transformed : await TakeStarts(walk, graph, cancellationToken).ConfigureAwait(false);
    }

    // The pipelines started are the ones the stored graph states: a run cannot choose another, since those settings cannot be bound.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> TakeStarts(Walk walk, GraphPipelineConfiguration graph, CancellationToken cancellationToken)
    {
        foreach (var name in GraphPipelineUses.Of(graph)
                     .Where(use => string.Equals(use.Relation, PipelineUseRelations.Calls, StringComparison.Ordinal))
                     .Select(use => use.Name))
        {
            walk.Called.Add(name);
            var read = (await _pipelines.Get(name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
                .NoValueWhenMissing();

            // A name no pipeline has stays among the called names; a failed read is not an absent pipeline.
            if (!read.HasSucceeded(out var child))
            {
                return read.PassUp();
            }

            if (child is not null && walk.Seen.Add(child.Id))
            {
                walk.Waiting.Enqueue(child);
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> TakeTransformations(Walk walk, GraphPipelineConfiguration graph, CancellationToken cancellationToken)
    {
        var throughDataSets = await PipelineDataSetTransformations.Read(
            _dataSets,
            GraphPipelineUses.Of(graph).Where(use => string.Equals(use.Kind, PipelineUseKinds.DataSet, StringComparison.Ordinal)).Select(use => use.Name),
            _logger,
            cancellationToken).ConfigureAwait(false);
        if (!throughDataSets.HasSucceeded(out var applied) || applied is null)
        {
            return throughDataSets.PassUp();
        }

        var ids = graph.Components.SelectMany(component => component.Fields.SelectMany(field => field.TransformationChain).Select(step => step.TransformationId)
                .Concat(component.Stages.Select(stage => stage.ComputeTransformationId).OfType<Guid>()))
            .Concat(applied)
            .Distinct()
            .ToList();
        foreach (var id in ids.Where(id => walk.Seen.Add(id)))
        {
            var read = (await _transformations.Get(id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
                .NoValueWhenMissing();
            if (!read.HasSucceeded(out var transformation))
            {
                return read.PassUp();
            }

            // A transformation that is gone has no content; the run that names it fails on its own.
            if (transformation is null)
            {
                continue;
            }

            var added = Add(walk, RunContentKinds.Transformation, transformation);
            if (!added.IsSuccess)
            {
                return added;
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(60870, 90002, 91010)]
    private Result Add(Walk walk, string kind, IImplementationConfiguration configuration)
    {
        var fingerprint = _form.Fingerprint(configuration);
        if (!fingerprint.HasSucceeded(out var fingerprintValue) || fingerprintValue is null)
        {
            return fingerprint.PassUp();
        }

        walk.Content.Add(new RunContentEntry(kind, configuration.Id, configuration.Name, fingerprintValue));
        return Result.Succeeded();
    }

    private sealed class Walk
    {
        public Queue<IPipelineImplementationConfiguration> Waiting { get; } = new();

        public HashSet<Guid> Seen { get; } = [];

        public List<RunContentEntry> Content { get; } = [];

        public HashSet<string> Called { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
