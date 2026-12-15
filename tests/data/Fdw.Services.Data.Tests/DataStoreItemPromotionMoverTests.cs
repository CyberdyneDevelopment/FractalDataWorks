using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Promotions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-8983: the movers of a data path and a data container of a shared data store. A path or container is found by its Id, its lend rule is asked of
/// <see cref="IDataStoreItemOwnership.MayWrite"/> unchanged, what it sits in is what it reaches, and the move writes the one owning link under the target.
/// </summary>
public sealed class DataStoreItemPromotionMoverTests
{
    private static readonly Guid StoreId = Guid.Parse("0193f300-0000-7000-8000-000000000001");
    private static readonly Guid PathId = Guid.Parse("0193f300-0000-7000-8000-000000000002");
    private static readonly Guid ContainerId = Guid.Parse("0193f300-0000-7000-8000-000000000003");
    private static readonly Guid TargetId = Guid.Parse("0193f300-0000-7000-8000-000000000004");

    private readonly Mock<IDataStoreItemOwnership> _ownership = new();
    private readonly Mock<IConfigurationPlacement> _placement = new();
    private readonly DataStoreImplementationConfiguration _store = new()
    {
        Id = StoreId,
        Name = "SalesStore",
        Paths = [new DataPathConfiguration { Id = PathId, Name = "SalesPath", Containers = [new DataContainerConfiguration { Id = ContainerId, Name = "SalesTable" }] }],
    };

    private int Reads { get; set; }

    private IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>> _read =
        GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Success([]);

    public DataStoreItemPromotionMoverTests()
    {
        _read = GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Success([_store]);
        _ownership.Setup(o => o.Owners(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreItemOwners>.Success(
                new DataStoreItemOwners(Guid.NewGuid(), new Dictionary<Guid, DataStoreItemOwner>(), new Dictionary<Guid, DataStoreItemOwner>())));
        _ownership.Setup(o => o.MayWrite(StoreId, It.IsAny<DataStoreItemAddress>(), It.IsAny<DataStoreItemOwner?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreWritePermit>.Success(new DataStoreWritePermit("caller", null)));
        _placement.Setup(p => p.Reown(It.IsAny<PlacementRequest>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
    }

    [Fact]
    public async Task A_container_reaches_the_path_it_sits_in()
    {
        var prepared = await Prepare(DataContainerResourceKind.KindName, ContainerId);

        prepared.IsSuccess.ShouldBeTrue(prepared.CurrentMessage);
        var move = prepared.Value.ShouldNotBeNull();
        move.Label.ShouldBe("SalesTable");
        var reached = move.Reaches.ShouldHaveSingleItem();
        reached.Kind.Name.ShouldBe(DataPathResourceKind.KindName);
        reached.Id.ShouldBe(PathId);
        reached.Label.ShouldBe("SalesPath");
        move.Refusals.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_path_reaches_the_store_it_belongs_to_and_no_container()
    {
        var prepared = await Prepare(DataPathResourceKind.KindName, PathId);

        var move = prepared.Value.ShouldNotBeNull();
        move.Label.ShouldBe("SalesPath");
        var reached = move.Reaches.ShouldHaveSingleItem();
        reached.Kind.Name.ShouldBe("DataStore");
        reached.Id.ShouldBe(StoreId);
    }

    [Fact]
    public async Task The_lend_rule_is_asked_with_the_address_of_the_item_and_its_refusal_is_the_moves()
    {
        var refusal = GenericResult<DataStoreWritePermit>.Failure(new GenericMessage(MessageSeverity.Error, "the owner refuses the change", "Data-100301"));
        _ownership.Setup(o => o.MayWrite(StoreId, new DataStoreItemAddress("SalesStore", "SalesPath", "SalesTable"), It.IsAny<DataStoreItemOwner?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(refusal);

        var prepared = await Prepare(DataContainerResourceKind.KindName, ContainerId);

        var move = prepared.Value.ShouldNotBeNull();
        var refused = move.Refusals.ShouldHaveSingleItem();
        refused.Messages.ShouldContain(message => message.Code == "Data-100301");
    }

    [Fact]
    public async Task A_failure_that_is_not_a_refusal_is_passed_up_unchanged()
    {
        _ownership.Setup(o => o.Owners(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreItemOwners>.Failure(new GenericMessage(MessageSeverity.Error, "the owner rows could not be read", "Data-90001")));

        var prepared = await Prepare(DataContainerResourceKind.KindName, ContainerId);

        prepared.IsFailure.ShouldBeTrue();
        prepared.Messages.ShouldContain(message => message.Code == "Data-90001");
    }

    [Fact]
    public async Task A_failed_read_of_the_stores_is_passed_up_unchanged()
    {
        _read = GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Failure(new GenericMessage(MessageSeverity.Error, "the stores could not be read", "Data-90002"));

        var prepared = await Prepare(DataPathResourceKind.KindName, PathId);

        prepared.IsFailure.ShouldBeTrue();
        prepared.Messages.ShouldContain(message => message.Code == "Data-90002");
    }

    [Fact]
    public async Task An_item_no_store_holds_fails_the_preparation()
    {
        var prepared = await Prepare(DataContainerResourceKind.KindName, Guid.NewGuid());

        prepared.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task The_move_writes_the_one_owning_link_under_the_target_and_records_nothing_when_the_permit_does_not_ask_for_it()
    {
        var move = (await Prepare(DataContainerResourceKind.KindName, ContainerId)).Value.ShouldNotBeNull();

        var moved = await move.Move(await Unit(), TestContext.Current.CancellationToken);

        moved.IsSuccess.ShouldBeTrue(moved.CurrentMessage);
        _placement.Verify(
            p => p.Reown(
                It.Is<PlacementRequest>(request => request.Kind == DataContainerResourceKind.KindName && request.Id == ContainerId && request.Name == "SalesTable"),
                TargetId, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _ownership.Verify(
            o => o.RecordLend(It.IsAny<Guid>(), It.IsAny<DataStoreItemAddress>(), It.IsAny<DataPathConfiguration>(), It.IsAny<DataContainerConfiguration?>(),
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<DataStoreWritePermit>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task A_lend_past_an_owner_is_recorded_before_the_link_is_written_and_a_failed_record_writes_no_link()
    {
        var owner = new DataStoreItemOwner(Guid.NewGuid(), "Other", Guid.NewGuid(), "Org", Guid.NewGuid(), false);
        _ownership.Setup(o => o.MayWrite(StoreId, It.IsAny<DataStoreItemAddress>(), It.IsAny<DataStoreItemOwner?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreWritePermit>.Success(
                new DataStoreWritePermit("caller", new DataStoreOwnerBypass(owner, DataStoreOwnerBypassTypes.PlatformOverride))));
        _ownership.Setup(o => o.RecordLend(
                StoreId, It.IsAny<DataStoreItemAddress>(), It.IsAny<DataPathConfiguration>(), It.IsAny<DataContainerConfiguration?>(),
                It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<DataStoreWritePermit>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new GenericMessage(MessageSeverity.Error, "the record could not be written", "Data-90003")));
        var move = (await Prepare(DataContainerResourceKind.KindName, ContainerId)).Value.ShouldNotBeNull();

        var moved = await move.Move(await Unit(), TestContext.Current.CancellationToken);

        moved.IsFailure.ShouldBeTrue();
        moved.Messages.ShouldContain(message => message.Code == "Data-90003");
        _placement.Verify(
            p => p.Reown(It.IsAny<PlacementRequest>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task One_locator_reads_the_stores_once_for_every_item_it_finds()
    {
        var locator = new DataStoreItemLocator(_ =>
        {
            Reads++;
            return Task.FromResult(_read);
        });

        (await locator.FindPath(PathId, TestContext.Current.CancellationToken)).Value.ShouldNotBeNull();
        (await locator.FindContainer(ContainerId, TestContext.Current.CancellationToken)).Value.ShouldNotBeNull();
        (await locator.FindContainer(Guid.NewGuid(), TestContext.Current.CancellationToken)).Value.ShouldBeNull();

        Reads.ShouldBe(1);
    }

    private async Task<IGenericResult<IPreparedMove>> Prepare(string kindName, Guid itemId)
    {
        var locator = new DataStoreItemLocator(_ =>
        {
            Reads++;
            return Task.FromResult(_read);
        });
        var mover = kindName == DataContainerResourceKind.KindName
            ? new DataStoreItemPromotionMover(kindName, locator.FindContainer, DataStoreItemLocation.ReachedByContainer, _placement.Object, _ownership.Object, NullLogger.Instance)
            : new DataStoreItemPromotionMover(kindName, locator.FindPath, DataStoreItemLocation.ReachedByPath, _placement.Object, _ownership.Object, NullLogger.Instance);
        var source = new DataWorkspaceConfiguration { Id = Guid.NewGuid(), Name = "Sandbox" };
        var target = new DataWorkspaceConfiguration { Id = TargetId, Name = "Production" };
        return await mover.Prepare(new PromotionMoveRequest(source, target, itemId), TestContext.Current.CancellationToken);
    }

    private static async Task<ConfigurationWriteScope> Unit()
    {
        var transaction = new Mock<IDataGatewayTransaction>();
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.BeginTransaction("Platform", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataGatewayTransaction>.Success(transaction.Object));
        var begun = await ConfigurationWriteScope.Begin(gateway.Object, "Platform", NullLogger.Instance, TestContext.Current.CancellationToken);
        return begun.Value.ShouldNotBeNull();
    }
}
