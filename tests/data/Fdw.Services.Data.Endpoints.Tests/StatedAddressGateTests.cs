using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Data;
using Fdw.Services.Outbound;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-9244: a path, container name or endpoint that states an absolute http or https address is refused when a data store or data set is saved, the same
/// way a request that leaves the connection's address is refused where it is sent: <c>SERVICES-20191</c> for another host (listed or not), <c>SERVICES-20190</c>
/// for an address the list does not allow, and an address on the connection's own origin accepted.
/// </summary>
public sealed class StatedAddressGateTests
{
    private static readonly Guid ConnectionId = Guid.Parse("92440000-0000-0000-0000-000000000001");
    private static readonly Guid StoreId = Guid.Parse("92440000-0000-0000-0000-000000000002");

    private const string Own = "https://site.api.espn.com:443/apis/";
    private const string OtherListed = "https://statsapi.mlb.com:443/api/v1/teams";

    private static IConnectionConfigurationProvider Connections(string? implementation, string root)
    {
        var connection = new MockConnectionConfiguration { Id = ConnectionId, Name = "Scores", Implementation = implementation ?? string.Empty, Root = root };
        var provider = new Mock<IConnectionConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(ConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IConnectionImplementationConfiguration>.Succeeded(connection));
        return provider.Object;
    }

    // The two listed hosts, and a CheckBound that is the origin comparison the real policy makes.
    private static IOutboundAddressPolicy Policy()
    {
        var listed = new[] { "site.api.espn.com", "statsapi.mlb.com" };
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);
        policy.Setup(p => p.Check(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Uri address, CancellationToken _) => Array.IndexOf(listed, address.Host) >= 0
                ? Result.Succeeded()
                : Failure.From(ServicesResultCodes.ByName("OutboundAddressNotAllowed"), ResultDetails.Create("address", address.ToString())));
        policy.Setup(p => p.CheckBound(It.IsAny<Uri>(), It.IsAny<Uri>()))
            .Returns((Uri own, Uri requested) => own.Authority == requested.Authority
                ? Result.Succeeded()
                : Failure.From(ServicesResultCodes.ByName("RequestLeavesConnectionAddress"), ResultDetails.Create("address", requested.ToString())));
        return policy.Object;
    }

    private static Task<Result> Admit(IConnectionConfigurationProvider connections, Guid? connectionId, params string?[] stated)
    {
        var policy = Policy();
        return StatedAddressGate.Admit(connections, connectionId, "Scores", stated, () => policy, NullLogger<StatedAddressGateTests>.Instance, TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Category", "Data.FDW9244")]
    public async Task ARelativePathAndANameAreNotJudged()
    {
        var connections = new Mock<IConnectionConfigurationProvider>(MockBehavior.Strict);

        (await Admit(connections.Object, ConnectionId, "teams/1", "nfl", "/apis/teams", null)).IsSuccess.ShouldBeTrue();
        connections.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Category", "Data.FDW9244")]
    public async Task AnAbsoluteAddressOnTheConnectionsOwnOriginIsAccepted()
        => (await Admit(Connections("ProbeAddressed", Own), ConnectionId, Own + "teams")).IsSuccess.ShouldBeTrue();

    [Fact]
    [Trait("Category", "Data.FDW9244")]
    public async Task AnAbsoluteAddressOnAnotherListedHostIsRefusedWithRequestLeavesConnectionAddress()
    {
        var result = await Admit(Connections("ProbeAddressed", Own), ConnectionId, OtherListed);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeSameAs(ServicesResultCodes.ByName("RequestLeavesConnectionAddress"));
    }

    [Fact]
    [Trait("Category", "Data.FDW9244")]
    public async Task AnAbsoluteAddressOnTheOwnOriginThatTheListDoesNotAllowIsRefusedWithOutboundAddressNotAllowed()
    {
        var result = await Admit(Connections("ProbeAddressed", "https://unlisted.example:443/"), ConnectionId, "https://unlisted.example:443/teams");

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeSameAs(ServicesResultCodes.ByName("OutboundAddressNotAllowed"));
    }

    [Fact]
    [Trait("Category", "Data.FDW9244")]
    public async Task OneAddressAmongTheStatedValuesDecidesTheRefusal()
        => (await Admit(Connections("ProbeAddressed", Own), ConnectionId, "teams", Own + "teams", OtherListed)).IsFailure.ShouldBeTrue();

    [Fact]
    [Trait("Category", "Data.FDW9244")]
    public async Task AConnectionThatCallsNoAddressHasNothingAnAbsoluteAddressCouldReplace()
        => (await Admit(Connections("ProbeTransport", "unused"), ConnectionId, OtherListed)).IsSuccess.ShouldBeTrue();

    [Fact]
    [Trait("Category", "Data.FDW9244")]
    public async Task AnAbstractStoreHasNoConnectionAndSoNoAddress()
        => (await Admit(new Mock<IConnectionConfigurationProvider>(MockBehavior.Strict).Object, null, OtherListed)).IsSuccess.ShouldBeTrue();

    [Fact]
    [Trait("Category", "Data.FDW9244")]
    public async Task ADataSetSourceIsJudgedAgainstItsStoresConnection()
    {
        var store = Mock.Of<IDataStoreImplementationConfiguration>(s => s.Id == StoreId && s.Name == "Scores" && s.ConnectionId == ConnectionId);
        var stores = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);
        stores.Setup(s => s.Get("Scores", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store));
        var policy = Policy();

        var other = await StatedAddressGate.AdmitSources(
            stores.Object, () => Connections("ProbeAddressed", Own), [new CreateDataSetSourceRequest { SourceName = "A", DataStoreName = "Scores", HttpEndpoint = OtherListed }],
            () => policy, NullLogger<StatedAddressGateTests>.Instance, TestContext.Current.CancellationToken);
        var same = await StatedAddressGate.AdmitSources(
            stores.Object, () => Connections("ProbeAddressed", Own), [new CreateDataSetSourceRequest { SourceName = "A", DataStoreName = "Scores", HttpEndpoint = Own + "teams" }],
            () => policy, NullLogger<StatedAddressGateTests>.Instance, TestContext.Current.CancellationToken);

        other.Code.ShouldBeSameAs(ServicesResultCodes.ByName("RequestLeavesConnectionAddress"));
        same.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "Data.FDW9244")]
    public async Task ADataSetWhoseSourcesStateNoAddressReadsNeitherTheStoreNorTheConnection()
    {
        var stores = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);

        var result = await StatedAddressGate.AdmitSources(
            stores.Object, () => throw new InvalidOperationException("not asked"),
            [new CreateDataSetSourceRequest { SourceName = "A", DataStoreName = "Scores", ContainerName = "Teams", PathValue = "nfl" }],
            () => throw new InvalidOperationException("not asked"), NullLogger<StatedAddressGateTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        stores.VerifyNoOtherCalls();
    }
}
