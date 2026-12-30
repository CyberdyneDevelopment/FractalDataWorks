using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces.Map;

/// <summary>FDW-1195: the summary counts from the domain tables, and a count it cannot give is null and named, never 0.</summary>
[Collection(nameof(ServicesTestCollection))]
public class MapSummaryReaderTests
{
    [Fact]
    public async Task EachCountedKindIsTheTotalOfItsDomainTableOrTheSizeOfItsAttachmentList()
    {
        var held = new Dictionary<string, IReadOnlyCollection<Guid>>(StringComparer.Ordinal)
        {
            [MapKinds.DataStore] = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()],
        };

        var summary = await MapSummaryReader.Count(
            new DomainOnlyMapSelection(held: held), Counts(dataSets: 12, pipelines: 3), NullLogger.Instance, TestContext.Current.CancellationToken);

        summary.HasSucceeded(out var summaryValue).ShouldBeTrue();
        summaryValue!.Nodes[MapKinds.DataSet].ShouldBe(12);
        summaryValue.Nodes[MapKinds.Pipeline].ShouldBe(3);
        summaryValue.Nodes[MapKinds.DataStore].ShouldBe(3);
    }

    [Fact]
    public async Task AKindWithNoCountIsNullAndNamedNotZero()
    {
        var held = new Dictionary<string, IReadOnlyCollection<Guid>>(StringComparer.Ordinal) { [MapKinds.DataStore] = [] };

        var summary = (await MapSummaryReader.Count(
            new DomainOnlyMapSelection(held: held), Counts(dataSets: null, pipelines: 0), NullLogger.Instance, TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!;

        summary.Nodes[MapKinds.DataSet].ShouldBeNull();
        summary.NotCounted.ShouldContain("nodes." + MapKinds.DataSet);
        summary.Nodes[MapKinds.Pipeline].ShouldBe(0);
        summary.NotCounted.ShouldNotContain("nodes." + MapKinds.Pipeline);
        summary.Nodes["Stage"].ShouldBeNull();
        summary.Edges[MapRelations.ConsumedBy].ShouldBeNull();
        summary.NotCounted.ShouldContain("edges." + MapRelations.ConsumedBy);
    }

    [Fact]
    public async Task AnOrganizationScopeIsChosenByReadingPipelinesSoNothingInItIsCounted()
    {
        var summary = (await MapSummaryReader.Count(
            new DomainOnlyMapSelection(MapScopeKinds.Organization), Counts(), NullLogger.Instance, TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!;

        summary.Nodes.Values.ShouldAllBe(count => count == null);
    }

    [Fact]
    public async Task ConnectionsQualityRulesAndSchedulesAreCountedFromTheirDomainTablesInTheEverythingScope()
    {
        var held = new Dictionary<string, IReadOnlyCollection<Guid>>(StringComparer.Ordinal) { [MapKinds.DataStore] = [] };
        var counts = Counts(dataSets: 12, pipelines: 3, connections: 7, qualityRules: 5, schedules: 2);

        var summary = (await MapSummaryReader.Count(new DomainOnlyMapSelection(held: held), counts, NullLogger.Instance, TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!;

        summary.Nodes[MapKinds.Connection].ShouldBe(7);
        summary.Nodes[MapKinds.QualityRule].ShouldBe(5);
        summary.Nodes[MapKinds.Schedule].ShouldBe(2);
        summary.NotCounted.ShouldNotContain("nodes." + MapKinds.Connection);
        summary.Nodes["Workspace"].ShouldBeNull();
        summary.NotCounted.ShouldContain("nodes.Workspace");
    }

    [Fact]
    public async Task AWorkspaceScopeHoldsNoConnectionsQualityRulesOrSchedulesSoNoneIsCounted()
    {
        var held = new Dictionary<string, IReadOnlyCollection<Guid>>(StringComparer.Ordinal)
        {
            [MapKinds.DataSet] = [Guid.NewGuid()],
            [MapKinds.DataStore] = [],
            [MapKinds.Pipeline] = [],
        };
        var counts = Counts(connections: 7, qualityRules: 5, schedules: 2);

        var summary = (await MapSummaryReader.Count(
            new DomainOnlyMapSelection(MapScopeKinds.Workspace, workspace: "sales", held: held), counts, NullLogger.Instance,
            TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!;

        summary.Nodes[MapKinds.Connection].ShouldBeNull();
        summary.Nodes[MapKinds.QualityRule].ShouldBeNull();
        summary.Nodes[MapKinds.Schedule].ShouldBeNull();
        summary.NotCounted.ShouldContain("nodes." + MapKinds.Schedule);
    }

    // The counts over domain tables with these totals; a table a test does not state lists three.
    private static MapKindCounts Counts(int? dataSets = 3, int? pipelines = 3, int? connections = 3, int? qualityRules = 3, int? schedules = 3)
        => new(new MapCountProviders(
            Records<DomainConfiguration>(dataSets),
            Records<DataStoreDomainConfiguration>(total: 3),
            Records<DomainConfiguration>(pipelines),
            Records<ConnectionDomainConfiguration>(connections),
            Records<DomainConfiguration>(qualityRules),
            Records<DomainConfiguration>(schedules)));

    // A domain list, asked for a page of one row and its total.
    private static IDomainRecordProvider<TDomain> Records<TDomain>(int? total)
        where TDomain : DomainConfiguration
    {
        var records = new Mock<IDomainRecordProvider<TDomain>>();
        records
            .Setup(r => r.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ConfigurationPage<TDomain>>.Succeeded(new ConfigurationPage<TDomain>(0, 1, false, _ => AsyncEnumerable.Empty<TDomain>(), total)));
        return records.Object;
    }
}
