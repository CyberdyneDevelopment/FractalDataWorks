using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.Pipelines;

/// <summary>
/// FDW-1937: whether a pipeline requires approval to run is read from the graph a save states and written back by a read, and a payload
/// that omits it states false.
/// </summary>
public sealed class GraphRequireApprovalMappingTests
{
    private static GraphPayload Payload(bool requireApprovalToRun) => new()
    {
        Implementation = "Graph",
        Name = "Nightly",
        IsEnabled = true,
        LinkCapacity = 4,
        MaxParallelRuns = 1,
        OverflowBehavior = "Queue",
        RequireApprovalToRun = requireApprovalToRun,
    };

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSettingIsReadIntoTheStoredGraphAndWrittenBack(bool requireApprovalToRun)
    {
        var read = GraphPayloadReader.Read(Payload(requireApprovalToRun), System.Guid.NewGuid(), NullLogger.Instance);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue!.RequireApprovalToRun.ShouldBe(requireApprovalToRun);
        GraphPayloadWriter.Write(readValue).RequireApprovalToRun.ShouldBe(requireApprovalToRun);
        PipelineDetailMapper.Map(readValue).RequireApprovalToRun.ShouldBe(requireApprovalToRun);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void APayloadThatOmitsTheSettingStatesFalse()
    {
        var payload = new GraphPayload { Implementation = "Graph", Name = "Nightly", IsEnabled = true, LinkCapacity = 4, MaxParallelRuns = 1, OverflowBehavior = "Queue" };

        payload.RequireApprovalToRun.ShouldBeFalse();
        GraphPayloadReader.Read(payload, System.Guid.NewGuid(), NullLogger.Instance).ShouldHaveSucceeded()!.RequireApprovalToRun.ShouldBeFalse();
    }
}
