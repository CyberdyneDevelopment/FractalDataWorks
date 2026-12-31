using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Descriptions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-7096: the data store and transformation endpoints answer a cancel at any read or write they make as that cancel (HTTP 499): not a 404, not
/// DataStoreNotFound or TransformationNotFound (FDW-7031), and not a 200 for work that did not finish. Each test changes one answer of
/// <see cref="DataStoreEndpointStandIns"/> to a cancel.
/// </summary>
public sealed class DataStoreEndpointsCancelTests
{
    private readonly DataStoreEndpointStandIns _standIns = new();

    private sealed class DeleteProbe(IDataStoreConfigurationProvider stores)
        : DeleteDataStoreEndpointBase<IDataStoreImplementationConfiguration>(
            NullLogger<DeleteDataStoreEndpointBase<IDataStoreImplementationConfiguration>>.Instance, stores);

    private sealed class GetProbe(IDataStoreConfigurationProvider stores, ConnectionConfigurationProvider connections, IAuthorizationService authorization)
        : GetDataStoreEndpointBase(NullLogger<GetDataStoreEndpointBase>.Instance, stores, connections, authorization);

    private sealed class DiscoverProbe(IDataStoreConfigurationProvider stores, ISchemaInformationService schema)
        : DiscoverDataStoreEndpointBase(stores, schema, NullLogger<DiscoverDataStoreEndpointBase>.Instance);

    private sealed class UpdateProbe(IDataStoreConfigurationProvider stores, IConnectionConfigurationProvider connections)
        : UpdateDataStoreEndpointBase<IDataStoreImplementationConfiguration>(
            NullLogger<UpdateDataStoreEndpointBase<IDataStoreImplementationConfiguration>>.Instance, stores, connections)
    {
        // Why these throw: every test here answers before the store is changed or mapped, so reaching either is the defect it catches.
        protected override IDataStoreImplementationConfiguration UpdateConfiguration(IDataStoreImplementationConfiguration existing, UpdateDataStoreRequest request, Guid? resolvedConnectionId)
            => throw new InvalidOperationException("A cancelled read must answer before the store is changed.");

        protected override DataStoreDetailResponse MapToDetail(IDataStoreImplementationConfiguration savedConfig, UpdateDataStoreRequest request)
            => throw new InvalidOperationException("A cancelled read must answer before the store is mapped.");
    }

    private sealed class UpdateTransformationProbe(ITransformationConfigurationProvider transformations, IEffectiveSettingsProvider settings)
        : UpdateTransformationEndpointBase(NullLogger<UpdateTransformationEndpointBase>.Instance, transformations, settings);

    private static DiscoverDataStoreRequest Discovery() => new()
    {
        Name = DataStoreEndpointStandIns.Name,
        ExcludedSchemas = ["sys"],
        DiscoverViews = false,
        DiscoverIndexes = false,
        DiscoverForeignKeys = false,
        DiscoverDescriptions = false,
    };

    // A discovery that adds nothing, as a source with nothing new answers.
    private static Mock<ISchemaInformationService> Schema()
    {
        var schema = new Mock<ISchemaInformationService>(MockBehavior.Strict);
        schema.Setup(s => s.DiscoverInto(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<DataStoreDiscoveryOptions>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreSchemaImportResult>.Succeeded(new DataStoreSchemaImportResult(0, 0, 0, 0, 0, 0)));
        return schema;
    }

    private async Task<int> Discover(Mock<ISchemaInformationService> schema)
    {
        var endpoint = Factory.Create<DiscoverProbe>(_standIns.Services(), _standIns.Stores.Object, schema.Object);
        await endpoint.HandleAsync(Discovery(), CancellationToken.None);
        return endpoint.HttpContext.Response.StatusCode;
    }

    private async Task<int> Get()
    {
        // The caller may not read connections, so no connection is read: the store's own reads are what is tested.
        var authorization = new Mock<IAuthorizationService>(MockBehavior.Strict);
        authorization.Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), "connections:read")).ReturnsAsync(AuthorizationResult.Failed());
        var connections = new ConnectionConfigurationProvider(
            NullLogger<ConnectionConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "conn", "Connection", new Lazy<IConfigurationPlacement>(() => new UnavailablePlacement()),
            new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, new UnavailableAppLinks(),
            new Lazy<IConnectionPurposeGate>(() => new Mock<IConnectionPurposeGate>(MockBehavior.Strict).Object));
        var endpoint = Factory.Create<GetProbe>(_standIns.Services(), _standIns.Stores.Object, connections, authorization.Object);

        await endpoint.HandleAsync(new DataStoreNameRequest { Name = DataStoreEndpointStandIns.Name }, CancellationToken.None);
        return endpoint.HttpContext.Response.StatusCode;
    }

    private async Task<int> Delete()
    {
        var endpoint = Factory.Create<DeleteProbe>(_standIns.Services(), _standIns.Stores.Object);
        await endpoint.HandleAsync(new DataStoreNameRequest { Name = DataStoreEndpointStandIns.Name }, CancellationToken.None);
        return endpoint.HttpContext.Response.StatusCode;
    }

    [Fact]
    public async Task ADeleteWhoseExistenceReadWasCancelledIsAnswered499()
    {
        _standIns.Stores.Setup(s => s.Get(DataStoreEndpointStandIns.Name, It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IDataStoreImplementationConfiguration>());

        (await Delete()).ShouldBe(CancelledResult.HttpStatus);
        _standIns.Writes.Verify(w => w.DeleteStore(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ACancelledDeleteOfTheStoreIsAnswered499()
    {
        _standIns.Writes.Setup(w => w.DeleteStore(DataStoreEndpointStandIns.StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Plain());

        (await Delete()).ShouldBe(CancelledResult.HttpStatus);
    }

    [Fact]
    public async Task AGetWhoseStoreReadWasCancelledIsAnswered499NotNotFound()
    {
        _standIns.Stores.Setup(s => s.Get(DataStoreEndpointStandIns.Name, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancels.Of<IDataStoreImplementationConfiguration>());

        (await Get()).ShouldBe(CancelledResult.HttpStatus);
    }

    // The endpoint shows each path's and container's owner through one Standings read (FDW-8015), so a cancel of that read is the one tested.
    [Fact]
    public async Task AGetWhoseOwnersReadWasCancelledIsAnswered499()
    {
        _standIns.Ownership.Setup(o => o.Standings(It.IsAny<IReadOnlyList<DataStoreItemReference>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancels.Of<IReadOnlyList<DataStoreItemStanding>>());

        (await Get()).ShouldBe(CancelledResult.HttpStatus);
    }

    [Fact]
    public async Task ADiscoveryWhoseStoreReadWasCancelledIsAnswered499NotDataStoreNotFound()
    {
        _standIns.Stores.Setup(s => s.Get(DataStoreEndpointStandIns.Name, It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IDataStoreImplementationConfiguration>());

        (await Discover(new Mock<ISchemaInformationService>(MockBehavior.Strict))).ShouldBe(CancelledResult.HttpStatus);
    }

    // The endpoint reads PermitWrite by IsFailure, so a cancel there goes on to open the source and save the store.
    [Fact]
    public async Task ADiscoveryWhoseWriteCheckWasCancelledIsAnswered499AndOpensNothing()
    {
        _standIns.Stores.Setup(s => s.PermitWrite(DataStoreEndpointStandIns.StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Plain());
        var schema = Schema();

        (await Discover(schema)).ShouldBe(CancelledResult.HttpStatus);
        schema.Verify(
            s => s.DiscoverInto(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<DataStoreDiscoveryOptions>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ACancelledDiscoveryIsAnswered499AndSavesNothing()
    {
        var schema = new Mock<ISchemaInformationService>(MockBehavior.Strict);
        schema.Setup(s => s.DiscoverInto(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<DataStoreDiscoveryOptions>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancels.Of<DataStoreSchemaImportResult>());

        (await Discover(schema)).ShouldBe(CancelledResult.HttpStatus);
        _standIns.Writes.Verify(w => w.UpdateStore(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // The endpoint reads the save by IsFailure, so a cancelled save would answer 200 with the discovery's counts.
    [Fact]
    public async Task ADiscoveryWhoseSaveWasCancelledIsAnswered499Not200()
    {
        _standIns.Writes.Setup(w => w.UpdateStore(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Plain());

        (await Discover(Schema())).ShouldBe(CancelledResult.HttpStatus);
    }

    [Fact]
    public async Task AnUpdateWhoseStoreReadWasCancelledIsAnswered499NotNotFound()
    {
        _standIns.Stores.Setup(s => s.Get(DataStoreEndpointStandIns.Name, It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IDataStoreImplementationConfiguration>());
        var endpoint = Factory.Create<UpdateProbe>(_standIns.Services(), _standIns.Stores.Object, new Mock<IConnectionConfigurationProvider>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(new UpdateDataStoreRequest { Name = DataStoreEndpointStandIns.Name }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
    }

    [Fact]
    public async Task AnUpdateOfATransformationWhoseReadWasCancelledIsAnswered499NotNotFound()
    {
        var transformations = new Mock<ITransformationConfigurationProvider>(MockBehavior.Strict);
        transformations.Setup(t => t.Get("TrimName", It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<ITransformationImplementationConfiguration>());
        var endpoint = Factory.Create<UpdateTransformationProbe>(
            _standIns.Services(), transformations.Object, new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(new UpdateTransformationRequest { Name = "TrimName" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
    }
}
