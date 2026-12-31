using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Endpoints;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.Scheduling;

/// <summary>
/// The schedule list shows what the single read shows (FDW-1168): a collection below the depth a read asked for comes back empty,
/// so the list must read as deep as the members its rows carry (run parameters and run roles are child collections).
/// </summary>
public sealed class ScheduleListReadTests
{
    private sealed class ProbeList(IScheduleConfigurationProvider provider)
        : ListSchedulesEndpointBase(NullLogger<ListSchedulesEndpointBase>.Instance, provider)
    {
        public Task<Result<List<ScheduleSummaryDto>>> Load(CancellationToken cancellationToken) =>
            LoadItems(new ListSchedulesRequest(), cancellationToken);

        // The search a request with ?q= asks for, read the way the list reads it.
        public void Searching(string text)
        {
            // The parse reads the host's gateway provider for the most identifiers a request may state (FDW-7106).
            var gateways = new Mock<IConfigurationGatewayProvider>();
            gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
            var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(gateways.Object).BuildServiceProvider() };
            context.Request.QueryString = new QueryString($"?q={Uri.EscapeDataString(text)}");
            Search = ListSearch.Parse(context, NullLogger<ProbeList>.Instance).ShouldHaveSucceeded().ShouldNotBeNull();
        }
    }

    private static ScheduleImplementationConfiguration Schedule(bool childrenRead)
    {
        var schedule = new ScheduleImplementationConfiguration
        {
            Id = Guid.NewGuid(),
            Name = "UsgsEveryFifteenMinutes",
            PipelineId = Guid.NewGuid(),
            PipelineName = "Usgs",
            Implementation = "Interval",
            IntervalSeconds = 900
        };
        if (childrenRead)
        {
            schedule.ReplaceRunRoles(["Admin"]);
            schedule.Parameters["Region"] = "West";
        }

        return schedule;
    }

    // A provider that behaves as the real one does: the children are there only when the read asked for them.
    private static ProbeList ListOver(out Mock<IScheduleConfigurationProvider> provider)
    {
        provider = new Mock<IScheduleConfigurationProvider>();
        provider
            .Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery _, int levels, ConfigurationReadOptions _, CancellationToken _) =>
                Result<ConfigurationPage<IScheduleImplementationConfiguration>>.Succeeded(new ConfigurationPage<IScheduleImplementationConfiguration>(
                    0, int.MaxValue - 1, false, _ => Stream(Schedule(childrenRead: levels >= ConfigurationLevels.Children)))));
        return new ProbeList(provider.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task AListedScheduleShowsTheRolesAndParametersTheSingleReadShows()
    {
        var list = ListOver(out _);

        var result = await list.Load(TestContext.Current.CancellationToken);

        var row = result.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem();
        row.RunRoles.ShouldNotBeNull().ShouldBe(["Admin"]);
        row.Parameters.ShouldNotBeNull().ShouldHaveSingleItem().Name.ShouldBe("Region");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task TheListReadsAtTheDepthTheMapperNeeds()
    {
        var list = ListOver(out var provider);

        await list.Load(TestContext.Current.CancellationToken);

        provider.Verify(
            p => p.Get(It.IsAny<DomainQuery>(), ScheduleDtoMapper.ReadLevels, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()), Times.Once);
        ScheduleDtoMapper.ReadLevels.ShouldBeGreaterThanOrEqualTo(ConfigurationLevels.Children);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task TheSearchTheListWasGivenIsInTheOneQueryThatReadsEverySchedule()
    {
        var list = ListOver(out var provider);
        list.Searching("nightly");

        await list.Load(TestContext.Current.CancellationToken);

        provider.Verify(
            p => p.Get(It.Is<DomainQuery>(q => q.Search != null && q.Search.Text == "nightly" && q.Skip == 0 && !q.IncludeTotal), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static async IAsyncEnumerable<IScheduleImplementationConfiguration> Stream(IScheduleImplementationConfiguration schedule)
    {
        yield return schedule;
        await Task.CompletedTask.ConfigureAwait(false);
    }
}
