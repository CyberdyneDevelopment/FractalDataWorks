using System;
using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>FDW-11088: a run that waited does not execute once its pipeline is turned off.</summary>
public sealed class PipelineRunOffCheckTests
{
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(false, 10, true)]
    [InlineData(true, null, true)]
    public async Task AWaitingRunExecutesOnlyWhileItsPipelineIsOnOrAsATrial(bool enabled, int? testRowsPerSource, bool executes)
    {
        var pipeline = new GraphPipelineConfiguration { Id = Guid.CreateVersion7(), Name = "Consolidate", Implementation = "Graph", IsEnabled = enabled };
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Guid.CreateVersion7(), PipelineId = pipeline.Id, PipelineName = pipeline.Name, TriggerSource = "Manual", RunRoles = [],
            TestRowsPerSource = testRowsPerSource
        };
        await using var services = new ServiceCollection().BuildServiceProvider();

        var judged = await PipelineRunOffCheck.Judge(
            services, request, pipeline, NullLogger<PipelineRunOffCheckTests>.Instance, TestContext.Current.CancellationToken);

        judged.IsSuccess.ShouldBe(executes);
    }
}
