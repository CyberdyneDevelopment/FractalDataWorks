using Shouldly;
using Xunit;

namespace Fdw.Services.Hosts.Tests;

/// <summary>What a host carries out follows from what its PipelineRuns row states: a store named, whether it carries out runs and whether it takes up queued runs.</summary>
public sealed class HostPipelineRunsTests
{
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    [InlineData("OpsDb", true, true, true, true)]
    [InlineData("OpsDb", true, false, true, false)]
    [InlineData("OpsDb", false, true, false, false)]
    [InlineData("OpsDb", false, false, false, false)]
    [InlineData(null, true, true, false, false)]
    [InlineData("", true, true, false, false)]
    public void TheRunModesAHostCarriesOutFollowFromItsRow(string? store, bool carriesOutRuns, bool takesQueuedRuns, bool atOnce, bool queued)
    {
        var runs = new HostPipelineRuns("FdwReference.Etl.Server", store, carriesOutRuns, takesQueuedRuns);

        runs.HostsAtOnceRuns.ShouldBe(atOnce);
        runs.HostsQueuedRuns.ShouldBe(queued);
    }
}
