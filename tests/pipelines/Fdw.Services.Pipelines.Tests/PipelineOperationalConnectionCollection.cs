using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// Tests that set <c>PipelineServiceTypes.OperationalConnection</c> change a value the whole process reads, so the classes that set it
/// run one after another and none reads it while another has set it to something else.
/// </summary>
[CollectionDefinition(nameof(PipelineOperationalConnectionCollection))]
public sealed class PipelineOperationalConnectionCollection
{
}
