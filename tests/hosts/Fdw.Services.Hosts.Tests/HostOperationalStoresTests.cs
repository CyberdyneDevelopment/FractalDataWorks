using System.Threading.Tasks;
using Fdw.Services.Hosts;
using Shouldly;
using Xunit;

namespace Fdw.Services.Hosts.Tests;

/// <summary>FDW-10819: the store the host's PipelineRuns row holds is one the platform keeps its own rows in.</summary>
[Trait("Category", "Security")]
public sealed class HostOperationalStoresTests
{
    [Theory]
    [InlineData("OpsDb", 1)]
    [InlineData(null, 0)]
    [Trait("Priority", "P0")]
    public async Task TheStoreOfTheHostsRunsIsGiven(string? store, int count)
    {
        var names = await new HostOperationalStores(new HostPipelineRuns("api", store, true, true)).Names(TestContext.Current.CancellationToken);

        names.IsSuccess.ShouldBeTrue();
        names.ShouldHaveSucceeded().ShouldNotBeNull().Count.ShouldBe(count);
        if (store is not null)
        {
            names.ShouldHaveSucceeded().ShouldBe([store]);
        }
    }
}
