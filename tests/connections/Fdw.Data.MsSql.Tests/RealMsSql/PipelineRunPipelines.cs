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
            .ReturnsAsync((Guid id, CancellationToken _) => GenericResult<IEtlPipeline>.Success(_pipelines[id]));
        provider.Setup(p => p.Get(It.IsAny<IGenericConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IGenericConfiguration read, CancellationToken _) => GenericResult<IEtlPipeline>.Success(_pipelines[read.Id]));
        return provider.Object;
    }

    /// <summary>Makes the provider of the pipelines' configurations.</summary>
    /// <returns>The provider.</returns>
    public static IPipelineConfigurationProvider Configurations()
    {
        var provider = new Mock<IPipelineConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, int _, ConfigurationReadOptions _, CancellationToken _) =>
                GenericResult<IPipelineImplementationConfiguration>.Success(Mock.Of<IPipelineImplementationConfiguration>(pipeline => pipeline.Id == id)));
        return provider.Object;
    }

    /// <summary>Makes the role grants, which grant nothing.</summary>
    /// <returns>The grants.</returns>
    public static IRoleGrants Grants()
    {
        var grants = new Mock<IRoleGrants>();
        grants.Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Success([]));
        return grants.Object;
    }
}
