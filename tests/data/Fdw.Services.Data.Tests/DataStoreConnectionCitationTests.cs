using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-8397: data.DataStore holds no foreign key to conn.Connection, because the connection's row is versioned on write and its Id repeats. The data store provider asks the connection domain
/// whether the connection a store names is there, in the unit of every write of a store, so the framework's own save refuses a store that names a connection nothing holds, as the key
/// refused it from every caller. A store whose connection was retired still saves (the key let it through), and a check that cannot be made fails the write.
/// </summary>
[Trait("Category", "DataIntegrity")]
public sealed class DataStoreConnectionCitationTests
{
    private static readonly Guid ConnectionId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AStoreThatNamesAConnectionNothingHoldsIsRefusedNamingTheStoreAndTheId()
    {
        var provider = Provider(DataStoreDescriptionDoubles.Cited(CitedStates.Absent));

        var written = await provider.Written(Store(ConnectionId), null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("NflDb");
        written.CurrentMessage.ShouldNotBeNull().ShouldContain(ConnectionId.ToString());
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("not a connection");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AStoreWithNoConnectionIdIsRefusedToo()
    {
        var provider = Provider(DataStoreDescriptionDoubles.Cited(CitedStates.Absent));

        var written = await provider.Written(Store(Guid.Empty), null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AStoreWhoseConnectionExistsIsSaved()
    {
        var provider = Provider(DataStoreDescriptionDoubles.Cited(CitedStates.Current));

        var written = await provider.Written(Store(ConnectionId), null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AStoreWhoseConnectionWasRetiredStillSavesAsTheKeyLetItThrough()
    {
        var provider = Provider(DataStoreDescriptionDoubles.Cited(CitedStates.Retired));

        var written = await provider.Written(Store(ConnectionId), null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheCheckAsksTheConnectionDomainAboutTheIdTheStoreNames()
    {
        var cited = new Mock<ICitedConfigurations>(MockBehavior.Strict);
        cited
            .Setup(c => c.StateOf(It.Is<Citation>(citation => citation.Container == "conn.Connection"), ConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ICitedState>.Succeeded(CitedStates.Current));
        var provider = Provider(new Lazy<ICitedConfigurations>(() => cited.Object));

        var written = await provider.Written(Store(ConnectionId), null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        cited.Verify(c => c.StateOf(It.IsAny<Citation>(), ConnectionId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACheckThatCannotBeMadeFailsTheWrite()
    {
        var cited = new Mock<ICitedConfigurations>(MockBehavior.Strict);
        cited
            .Setup(c => c.StateOf(It.IsAny<Citation>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(DataStoreConfigurationProviderLog<DataStoreConnectionCitationTests>.ConnectionNotFound(NullLogger<DataStoreConnectionCitationTests>.Instance, "any message will do", ConnectionId)));
        var provider = Provider(new Lazy<ICitedConfigurations>(() => cited.Object));

        var written = await provider.Written(Store(ConnectionId), null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
    }

    // FDW-10801
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreWhoseConnectionServesAPurposeIsRefusedWithTheRefusalOfTheConnection()
    {
        var purposes = new Mock<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>(MockBehavior.Strict);
        purposes
            .Setup(gate => gate.Admit(ConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the connection serves a purpose")));
        var provider = Provider(
            DataStoreDescriptionDoubles.Cited(CitedStates.Current), new Lazy<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>(() => purposes.Object));

        var written = await provider.Written(Store(ConnectionId), null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldBe("the connection serves a purpose");
    }

    // FDW-10819
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreOnTheConnectionOfThePlatformsRowsIsRefusedAndTheStoresIdIsAskedWith()
    {
        var store = Store(ConnectionId);
        var purposes = new Mock<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>(MockBehavior.Strict);
        purposes.Setup(gate => gate.Admit(ConnectionId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        purposes
            .Setup(gate => gate.AdmitOwnData(ConnectionId, store.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the connection holds the platform's rows")));
        var provider = Provider(
            DataStoreDescriptionDoubles.Cited(CitedStates.Current), new Lazy<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>(() => purposes.Object));

        var written = await provider.Written(store, null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldBe("the connection holds the platform's rows");
    }

    private static DataStoreConfigurationProvider Provider(Lazy<ICitedConfigurations> cited) => Provider(cited, DataStoreDescriptionDoubles.Purposes());

    private static DataStoreConfigurationProvider Provider(Lazy<ICitedConfigurations> cited, Lazy<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate> purposes) => new(
        NullLogger<DataStoreConfigurationProvider>.Instance, Mock.Of<IConfigurationGatewayProvider>(), "ConfigurationDb", "data", "DataStore", new UnavailablePlacement(),
        Mock.Of<IAuthenticationContextAccessor>(), Mock.Of<ICrossTenantChangePolicy>(),
        DataStoreDescriptionDoubles.Writer(), DataStoreDescriptionDoubles.Reader(), DataStoreDescriptionDoubles.Queries(), cited, purposes);

    private static DataStoreImplementationConfiguration Store(Guid connectionId) => new()
    {
        Id = Guid.Parse("66666666-6666-6666-6666-666666666666"),
        Name = "NflDb",
        Domain = "DataStore",
        Implementation = "MsSql",
        ConnectionId = connectionId,
        Paths = [],
    };
}
