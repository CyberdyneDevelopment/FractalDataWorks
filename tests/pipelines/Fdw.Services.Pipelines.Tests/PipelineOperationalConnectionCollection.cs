using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// The classes that start the pipeline domain, its endpoints or its history reads run one after another: the domain's phases run once per process,
/// and a class that forces them changes what another sees. Each states its host's pipeline runs itself, as its PipelineRuns row would.
/// </summary>
[CollectionDefinition(nameof(PipelineOperationalConnectionCollection))]
public sealed class PipelineOperationalConnectionCollection
{
}
