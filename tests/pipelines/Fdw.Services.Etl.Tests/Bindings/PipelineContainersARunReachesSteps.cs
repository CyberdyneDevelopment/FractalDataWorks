using System;
using System.Threading.Tasks;
using Fdw.Services.Etl.Execution;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of PipelineContainersARunReaches.feature (FDW-8269): a container the pipeline itself names, judged at the start with the connection
/// that serves its store. The steps the features share are in <see cref="DataSetSourcesARunReachesSteps"/> and <see cref="GraphDataSetsARunReachesSteps"/>.
/// </summary>
[Binding]
internal sealed class PipelineContainersARunReachesSteps(DataSetSourcesARunReachesScenario scenario)
{
    [When("a run whose pipeline reads the container {string}.{string} of {string} is started")]
    public Task WhenARunReadsAContainer(string path, string container, string store)
        => scenario.Start(new PipelineReach("Landing", [], [new ReachedContainer(store, path, container, false)]) { PipelineId = Guid.CreateVersion7() });

    [When("a run whose pipeline writes the container {string}.{string} of {string} is started")]
    public Task WhenARunWritesAContainer(string path, string container, string store)
        => scenario.Start(new PipelineReach("Landing", [], [new ReachedContainer(store, path, container, true)]) { PipelineId = Guid.CreateVersion7() });
}
