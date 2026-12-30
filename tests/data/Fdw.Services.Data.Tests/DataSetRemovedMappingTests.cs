using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A field mapping a data set no longer holds has its transformation attachments closed, marked deleted, by the Transformation domain in the unit
/// of the write that removed it (FDW-8006). Which mappings a save or a delete removed is the configuration write path's to say, and is tested there.
/// </summary>
public sealed class DataSetRemovedMappingTests
{
    private const string Store = "PlatformConfiguration";

    private static readonly Guid FirstMapping = Guid.Parse("80060000-0000-0000-0000-000000000011");
    private static readonly Guid SecondMapping = Guid.Parse("80060000-0000-0000-0000-000000000012");

    private readonly List<(IDataCommand Command, DataStoreTarget Target)> _sent = [];

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderAsksToHearOfRemovedFieldMappings()
    {
        Provider().ShouldBeAssignableTo<IConfigurationChildRemovalObserver<Fdw.Data.DataSets.Abstractions.IDataSetImplementationConfiguration>>();
        Provider().ObservedChildTypes.ShouldBe([typeof(DataSetFieldMappingConfiguration)]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheAttachmentsOfEachRemovedMappingAreClosedAsADetachWritesThem()
    {
        var unit = await Unit(Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], null)), declared: true);

        var removed = await Provider().Removed(typeof(DataSetFieldMappingConfiguration), [FirstMapping, SecondMapping], unit, TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        _sent.Count.ShouldBe(2);
        _sent.ShouldAllBe(write => write.Target == new DataStoreTarget(Store, "transform", "FieldMappingTransformation"));
        var closed = _sent.Select(write => write.Command).Cast<ConfigurationRetireCommand>().ToList();
        closed.ShouldAllBe(command => command.MarkDeleted);
        closed.Select(command => command.FieldValues!["DataSetFieldMappingId"]).ShouldBe([(object)FirstMapping, SecondMapping]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAttachmentThatCannotBeClosedFailsTheWriteAndStops()
    {
        var unit = await Unit(Failure.From(new Fdw.Messages.GenericMessage("the store refused")), declared: true);

        var removed = await Provider().Removed(typeof(DataSetFieldMappingConfiguration), [FirstMapping, SecondMapping], unit, TestContext.Current.CancellationToken);

        removed.IsFailure.ShouldBeTrue();
        _sent.ShouldHaveSingleItem();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AStoreThatDoesNotDeclareTheAttachmentsRefusesTheWriteWithACode()
    {
        var unit = await Unit(Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], null)), declared: false);

        var removed = await Provider().Removed(typeof(DataSetFieldMappingConfiguration), [FirstMapping], unit, TestContext.Current.CancellationToken);

        removed.IsFailure.ShouldBeTrue();
        removed.Messages[^1].Code.ShouldBe("SERVICES-61096");
        _sent.ShouldBeEmpty();
    }

    private static DataSetConfigurationProvider Provider()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>().Object;
        var descriptions = new Mock<IDescriptionWriter>().Object;
        var reader = new Mock<IDescriptionReader>().Object;
        return new DataSetConfigurationProvider(
            NullLogger<DataSetConfigurationProvider>.Instance, gateways, Store, "data", "DataSet", new UnavailablePlacement(), descriptions, reader,
            new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateways, Store, "transform", "Transformation", descriptions,
                new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object, Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))),
            new global::System.Lazy<global::Fdw.Services.Data.IDataStoreConfigurationProvider>(() => new Mock<global::Fdw.Services.Data.IDataStoreConfigurationProvider>(MockBehavior.Strict).Object), new Fdw.Services.Configuration.UnavailableAppLinks());
    }

    // A unit over a store that declares the attachments or does not; every write is noted and answered as stated.
    private async Task<ConfigurationWriteScope> Unit(Result<ConfigurationWriteResult> answer, bool declared)
    {
        var transaction = new Mock<IDataGatewayTransaction>();
        transaction
            .Setup(t => t.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, target, _) => _sent.Add((command, target)))
            .ReturnsAsync(answer);

        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container("FieldMappingTransformation"))
            .Returns(declared
                ? Result<IDataContainer>.Succeeded(new Mock<IDataContainer>().Object)
                : Failure.From(new Fdw.Messages.GenericMessage("no such container")));
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(Store);
        store.Setup(s => s.Path("transform")).Returns(Result<IDataNodePath>.Succeeded(path.Object));

        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns(new List<IDataStore> { store.Object });
        gateway
            .Setup(g => g.BeginTransaction(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(transaction.Object));

        var begun = await ConfigurationWriteScope.Begin(gateway.Object, Store, NullLogger<DataSetRemovedMappingTests>.Instance, TestContext.Current.CancellationToken);
        return begun.ShouldHaveSucceeded().ShouldNotBeNull();
    }
}
