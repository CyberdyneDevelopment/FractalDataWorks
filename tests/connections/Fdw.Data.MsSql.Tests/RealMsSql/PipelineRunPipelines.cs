using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The pipelines of the runs of one test host, one for each run (FDW-10512).</summary>
internal sealed class PipelineRunPipelines
{
    private readonly ConcurrentDictionary<Guid, IEtlPipeline> _pipelines = new();

    /// <summary>Adds the pipeline of a run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="work">The work of the run.</param>
    /// <returns>The Id of the pipeline.</returns>
    public Guid Add(Guid run, PipelineRunWork work)
    {
        var pipeline = new Mock<IEtlPipeline>();
        pipeline.Setup(p => p.Execute(It.IsAny<PipelineExecutionOptions>(), It.IsAny<CancellationToken>()))
            .Returns((PipelineExecutionOptions _, CancellationToken token) => work.Do(run, token));
        var id = Guid.NewGuid();
        _pipelines[id] = pipeline.Object;
        return id;
    }

    /// <summary>Makes the provider of the pipelines.</summary>
    /// <returns>The provider.</returns>
    public IEtlPipelineProvider Provider()
    {
        var provider = new Mock<IEtlPipelineProvider>();
        provider.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => Result<IEtlPipeline>.Succeeded(_pipelines[id]));
        provider.Setup(p => p.Get(It.IsAny<IGenericConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IGenericConfiguration read, CancellationToken _) => Result<IEtlPipeline>.Succeeded(_pipelines[read.Id]));
        return provider.Object;
    }

    /// <summary>Makes the provider of the pipelines' configurations.</summary>
    /// <param name="read">What every read answers, or null for a stored pipeline.</param>
    /// <returns>The provider.</returns>
    public static IPipelineConfigurationProvider Configurations(Result<IPipelineImplementationConfiguration>? read = null)
    {
        var provider = new Mock<IPipelineConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, ConfigurationReadOptions _, CancellationToken _) =>
                read ?? Result<IPipelineImplementationConfiguration>.Succeeded(Mock.Of<IPipelineImplementationConfiguration>(pipeline => pipeline.Id == id)));
        return provider.Object;
    }

    /// <summary>The record of what a run of a pipeline was started with, as a start states it (FDW-11040).</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <returns>The record.</returns>
    public static IReadOnlyList<RunContentEntry> Content(Guid pipeline)
        => [new RunContentEntry(RunContentKinds.Pipeline, pipeline, "nightly-load", new string('a', 64))];

    /// <summary>The record of a start made before the pipeline was changed.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <returns>The record.</returns>
    public static IReadOnlyList<RunContentEntry> ContentBeforeAChange(Guid pipeline)
        => [new RunContentEntry(RunContentKinds.Pipeline, pipeline, "nightly-load", new string('c', 64))];

    /// <summary>Makes the reader of what a pipeline runs, which reads every pipeline as unchanged.</summary>
    /// <returns>The reader.</returns>
    public static IPipelineClosures Closures()
    {
        var closures = new Mock<IPipelineClosures>();
        closures.Setup(c => c.Of(It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IPipelineImplementationConfiguration pipeline, CancellationToken _) => Result<PipelineClosure>.Succeeded(new PipelineClosure(Content(pipeline.Id), [])));
        return closures.Object;
    }

    /// <summary>Makes the role grants, which grant nothing.</summary>
    /// <returns>The grants.</returns>
    public static IRoleGrants Grants()
    {
        var grants = new Mock<IRoleGrants>();
        grants.Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyCollection<string>>.Succeeded([]));
        return grants.Object;
    }
}
