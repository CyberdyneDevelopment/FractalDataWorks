using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-8785: a data set whose owner is a workspace is put in that workspace by the data set provider, in the unit of the write that saves the data set: the placement is asked to
/// re-own it under the stated workspace. An owner that is a user or an organization ends the ownership of the workspace that had the data set (FDW-11068). A refusal of the
/// placement fails the write.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class DataSetOwnerReownTests
{
    private static readonly Guid DataSetId = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid OwnerId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid FormerId = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    [Fact]
    public async Task AWorkspaceOwnedDataSetIsReownedUnderThatWorkspaceAsADataSet()
    {
        var placement = new RecordingPlacement();

        var written = await Written(placement, new DataSetOwner("Workspace", OwnerId));

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        var reowned = placement.Reowned.ShouldHaveSingleItem();
        reowned.Request.Kind.ShouldBe("DataSet");
        reowned.Request.Id.ShouldBe(DataSetId);
        reowned.WorkspaceId.ShouldBe(OwnerId);
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Organization")]
    public async Task AWorkspaceStopsOwningADataSetGivenToAUserOrAnOrganization(string kind)
    {
        var placement = new RecordingPlacement();

        var written = await Written(placement, new DataSetOwner(kind, OwnerId), new DataSetOwner("Workspace", FormerId));

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        placement.Reowned.ShouldBeEmpty();
        var disowned = placement.Disowned.ShouldHaveSingleItem();
        disowned.Request.Kind.ShouldBe("DataSet");
        disowned.Request.Id.ShouldBe(DataSetId);
        disowned.WorkspaceId.ShouldBe(FormerId);
    }

    // A link of a data set no workspace owned was written by a person or by the default placement, so it is kept.
    [Theory]
    [InlineData("User")]
    [InlineData("Organization")]
    public async Task ADataSetNoWorkspaceOwnedAsksNothingOfThePlacement(string former)
    {
        var placement = new RecordingPlacement();

        var written = await Written(placement, new DataSetOwner("User", OwnerId), new DataSetOwner(former, FormerId));

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        placement.Reowned.ShouldBeEmpty();
        placement.Disowned.ShouldBeEmpty();
    }

    [Fact]
    public async Task ADataSetGivenToAnotherWorkspaceIsReownedAndNotDisowned()
    {
        var placement = new RecordingPlacement();

        var written = await Written(placement, new DataSetOwner("Workspace", OwnerId), new DataSetOwner("Workspace", FormerId));

        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);
        placement.Reowned.ShouldHaveSingleItem().WorkspaceId.ShouldBe(OwnerId);
        placement.Disowned.ShouldBeEmpty();
    }

    [Fact]
    public async Task ARefusedDisownFailsTheWriteWithTheRefusal()
    {
        var placement = new RecordingPlacement { Refuses = true };

        var written = await Written(placement, new DataSetOwner("User", OwnerId), new DataSetOwner("Workspace", FormerId));

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("the placement refused");
        placement.Disowned.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AStoredRecordThatCannotBeReadRefusesTheWriteBeforeItOpensAUnit()
    {
        var provider = Provider(
            new RecordingPlacement(), new Mock<IDescriptionWriter>(MockBehavior.Strict).Object,
            HeldDataSet.Gateways(Failure.From(new GenericMessage("the store refused the query"))));

        var prepared = await provider.Prepare(DataSet(new DataSetOwner("User", OwnerId)), TestContext.Current.CancellationToken);

        prepared.IsFailure.ShouldBeTrue();
        prepared.CurrentMessage.ShouldNotBeNull().ShouldContain("the store refused the query");
    }

    [Fact]
    public async Task ARefusedReownFailsTheWriteWithTheRefusal()
    {
        var placement = new RecordingPlacement { Refuses = true };

        var written = await Written(placement, new DataSetOwner("Workspace", OwnerId));

        written.IsFailure.ShouldBeTrue();
        placement.Reowned.Count.ShouldBe(1);
    }

    // FDW-9475: a data view is saved through the data set provider, and the workspace its create states owns it as a DataView; any other data set as a DataSet.
    [Fact]
    public void AStatedWorkspaceOwnsADataViewAsADataViewAndADataSetAsADataSet()
    {
        var provider = Provider(new RecordingPlacement(), new Mock<IDescriptionWriter>().Object, HeldDataSet.Gateways());

        provider.StatedPlacementKind(new VariationDataSetConfiguration { Name = "orders-by-week", OwnerUserId = OwnerId }).ShouldBe("DataView");
        provider.StatedPlacementKind(new SimpleDataSetConfiguration { Name = "Orders" }).ShouldBe("DataSet");
    }

    // A data view a user owns may be owned by the workspace its create states, though it is never placed by default; a variation or a data set whose own row states a
    // workspace owner says two owners and is refused.
    [Fact]
    public void OnlyAThingWithNoWorkspaceOwnerOfItsOwnTakesAStatedWorkspace()
    {
        var provider = Provider(new RecordingPlacement(), new Mock<IDescriptionWriter>().Object, HeldDataSet.Gateways());
        var userView = new VariationDataSetConfiguration { Name = "orders-by-week", OwnerUserId = OwnerId };
        var scoped = new VariationDataSetConfiguration { Name = "Team/orders", OwnerWorkspaceId = OwnerId };
        var owned = new SimpleDataSetConfiguration { Name = "Orders" };
        DataSetOwners.Set(owned, new DataSetOwner("Workspace", OwnerId));

        provider.Needs(userView).ShouldBeFalse();
        provider.TakesStatedPlace(userView).ShouldBeTrue();
        provider.TakesStatedPlace(scoped).ShouldBeFalse();
        provider.TakesStatedPlace(owned).ShouldBeFalse();
        provider.TakesStatedPlace(new SimpleDataSetConfiguration { Name = "Plain" }).ShouldBeTrue();
    }

    private static SimpleDataSetConfiguration DataSet(DataSetOwner owner)
    {
        var dataSet = new SimpleDataSetConfiguration { Id = DataSetId, Name = "Orders", Description = "Orders placed" };
        DataSetOwners.Set(dataSet, owner);
        return dataSet;
    }

    private static DataSetConfigurationProvider Provider(RecordingPlacement placement, IDescriptionWriter writer, IConfigurationGatewayProvider gateways) => new(
        NullLogger<DataSetConfigurationProvider>.Instance, gateways, "PlatformConfiguration", "data", "DataSet", placement,
        writer, new Mock<IDescriptionReader>().Object, new Mock<IDescriptionQueries>().Object,
        new Mock<Fdw.Services.Data.Transformations.ITransformationAttachmentProvider>().Object,
        new Lazy<IDataStoreConfigurationProvider>(() => new Mock<IDataStoreConfigurationProvider>().Object), new UnavailableAppLinks());

    // The unit is passed through to the placement and never written to here: it only has to be a real one. The store holds the data set under its former owner, or not at all.
    private static async Task<Result> Written(RecordingPlacement placement, DataSetOwner owner, DataSetOwner? former = null)
    {
        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Language(It.IsAny<CancellationToken>())).ReturnsAsync(Result<string>.Succeeded("en-US"));
        writer
            .Setup(w => w.Save(It.IsAny<DescriptionKey>(), It.IsAny<string>(), It.IsAny<DescriptionOwner?>(), It.IsAny<string>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        writer
            .Setup(w => w.Delete(It.IsAny<DescriptionKey>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        writer
            .Setup(w => w.DescribeOwned(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DescriptionOwner>(), It.IsAny<IReadOnlyList<OwnedDescription>>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());

        var stored = former is null ? null : DataSet(former);
        var provider = Provider(placement, writer.Object, HeldDataSet.Gateways(stored));
        if (stored is not null) HeldDataSet.Register(provider, stored);
        var dataSet = DataSet(owner);

        var prepared = await provider.Prepare(dataSet, TestContext.Current.CancellationToken);
        if (!prepared.IsSuccess) return prepared;
        return await provider.Written(dataSet, await Unit(), TestContext.Current.CancellationToken);
    }

    private static async Task<ConfigurationWriteScope> Unit()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([]);
        gateway.Setup(g => g.BeginTransaction("PlatformConfiguration", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(new Mock<IDataGatewayTransaction>().Object));
        var begun = await ConfigurationWriteScope.Begin(gateway.Object, "PlatformConfiguration", NullLogger<DataSetOwnerReownTests>.Instance, TestContext.Current.CancellationToken);
        return begun.ShouldHaveSucceeded().ShouldNotBeNull();
    }

    private sealed class RecordingPlacement : IConfigurationPlacement
    {
        public bool Refuses { get; init; }

        public List<(PlacementRequest Request, Guid WorkspaceId)> Reowned { get; } = [];

        public List<(PlacementRequest Request, Guid WorkspaceId)> Disowned { get; } = [];

        public Task<Result> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result<bool>> JudgeDefaultPlace(PlacementRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<bool>.Succeeded(true));

        public Task<Result> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Reowned.Add((request, workspaceId));
            return Task.FromResult(Refuses ? Failure.From(new GenericMessage("the placement refused")) : Result.Succeeded());
        }

        public Task<Result> Disown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Disowned.Add((request, workspaceId));
            return Task.FromResult(Refuses ? Failure.From(new GenericMessage("the placement refused")) : Result.Succeeded());
        }

        public Task<Result<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<Guid>.Succeeded(Guid.Empty));

        public Task<Result> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result<Fdw.Data.Abstractions.IFilterNode>> InWorkspace(IReadOnlyList<string> kinds, string workspace, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
