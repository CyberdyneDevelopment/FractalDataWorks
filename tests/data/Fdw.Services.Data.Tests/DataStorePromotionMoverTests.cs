using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Promotions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-8982: the data store mover. A store has nothing a workspace must own with it and makes no refusal of its own; its move is the one owning link, written under the target
/// in the unit of the promotion through the placement the store's provider declares, and a refusal of the placement fails the move.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class DataStorePromotionMoverTests
{
    private static readonly Guid StoreId = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid SourceId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid TargetId = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    private readonly Mock<IConfigurationPlacement> _placement = new();

    private static PromotionMoveRequest Request() => new(
        new WorkspaceConfiguration { Id = SourceId, Name = "Sandbox" }, new WorkspaceConfiguration { Id = TargetId, Name = "Production" }, StoreId);

    private PreparedDataStoreMove Prepared()
    {
        var provider = new DataStoreConfigurationProvider(
            NullLogger<DataStoreConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "ConfigurationDb", "data", "DataStore", _placement.Object,
            new Mock<IAuthenticationContextAccessor>().Object, new Mock<ICrossTenantChangePolicy>().Object, DataStoreDescriptionDoubles.Writer(),
            DataStoreDescriptionDoubles.Reader(), DataStoreDescriptionDoubles.Queries(), DataStoreDescriptionDoubles.Cited(Fdw.Services.Abstractions.CitedStates.Current), DataStoreDescriptionDoubles.Purposes());
        var store = new DataStoreImplementationConfiguration { Id = StoreId, Name = "SalesStore" };
        return new PreparedDataStoreMove(provider, store, Request(), NullLogger<DataStorePromotionMover>.Instance);
    }

    private static async Task<ConfigurationWriteScope> Unit()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.BeginTransaction("Platform", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(new Mock<IDataGatewayTransaction>().Object));
        var begun = await ConfigurationWriteScope.Begin(gateway.Object, "Platform", NullLogger<DataStorePromotionMoverTests>.Instance, TestContext.Current.CancellationToken);
        return begun.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    [Fact]
    public void AStoreMoveHasNoRefusalOfItsOwnAndReachesNothing()
    {
        var move = Prepared();

        move.Label.ShouldBe("SalesStore");
        move.Refusals.ShouldBeEmpty();
        move.Reaches.ShouldBeEmpty();
    }

    [Fact]
    public async Task TheMoveIsTheOneOwningLinkWrittenUnderTheTargetInTheUnitOfThePromotion()
    {
        _placement.Setup(p => p.Reown(It.IsAny<PlacementRequest>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var unit = await Unit();

        var moved = await Prepared().Move(unit, TestContext.Current.CancellationToken);

        moved.IsSuccess.ShouldBeTrue(moved.CurrentMessage);
        _placement.Verify(
            p => p.Reown(It.Is<PlacementRequest>(request => request.Kind == "DataStore" && request.Id == StoreId && request.Name == "SalesStore"), TargetId, unit, It.IsAny<CancellationToken>()),
            Times.Once);
        _placement.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ARefusalOfThePlacementFailsTheMoveWithTheRefusalUnchanged()
    {
        var refusal = Failure.From(new Fdw.Messages.GenericMessage("the placement refused"));
        _placement.Setup(p => p.Reown(It.IsAny<PlacementRequest>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(refusal);

        var moved = await Prepared().Move(await Unit(), TestContext.Current.CancellationToken);

        moved.IsFailure.ShouldBeTrue();
        moved.Messages.ShouldBe(refusal.Messages);
    }
}
