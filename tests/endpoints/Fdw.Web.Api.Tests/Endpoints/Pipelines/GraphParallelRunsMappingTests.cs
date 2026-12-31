using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.Pipelines;

/// <summary>
/// FDW-3117: how many runs of a pipeline may run at once, and what happens to a run past that, are read from the graph a save states,
/// written back by a read, and shown in the pipeline's detail. A save that omits either is refused: neither has a default.
/// </summary>
public sealed class GraphParallelRunsMappingTests
{
    private static GraphPayload Payload() => new()
    {
        Implementation = "Graph",
        Name = "Nightly",
        IsEnabled = true,
        LinkCapacity = 4,
        MaxParallelRuns = 3,
        OverflowBehavior = "Refuse",
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheTwoValuesAreReadIntoTheStoredGraphWrittenBackAndShownInTheDetail()
    {
        var read = GraphPayloadReader.Read(Payload(), System.Guid.NewGuid(), NullLogger.Instance);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue!.MaxParallelRuns.ShouldBe(3);
        readValue.OverflowBehavior.ShouldBe("Refuse");
        GraphPayloadWriter.Write(readValue).MaxParallelRuns.ShouldBe(3);
        GraphPayloadWriter.Write(readValue).OverflowBehavior.ShouldBe("Refuse");
        PipelineDetailMapper.Map(readValue).MaxParallelRuns.ShouldBe(3);
        PipelineDetailMapper.Map(readValue).OverflowBehavior.ShouldBe("Refuse");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void APayloadThatOmitsEitherValueIsRefusedNamingIt()
    {
        var noLimit = Payload();
        noLimit.MaxParallelRuns = null;
        var noBehavior = Payload();
        noBehavior.OverflowBehavior = null;
        var blankBehavior = Payload();
        blankBehavior.OverflowBehavior = " ";

        GraphPayloadReader.Read(noLimit, System.Guid.NewGuid(), NullLogger.Instance).CurrentMessage.ShouldNotBeNull().ShouldContain("maxParallelRuns");
        GraphPayloadReader.Read(noBehavior, System.Guid.NewGuid(), NullLogger.Instance).CurrentMessage.ShouldNotBeNull().ShouldContain("overflowBehavior");
        GraphPayloadReader.Read(blankBehavior, System.Guid.NewGuid(), NullLogger.Instance).IsFailure.ShouldBeTrue();
    }
}
