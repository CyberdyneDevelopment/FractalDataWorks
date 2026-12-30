using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-7144: a cancelled read in the data store create's existence check is answered as the cancel (HTTP 499), and the create does not go ahead as though the name were free.
/// </summary>
public sealed class CreateDataStoreCancelTests
{
    private sealed class CreateProbe(IDataStoreConfigurationProvider stores, IConnectionConfigurationProvider connections, ISchemaInformationService schema)
        : CreateDataStoreEndpointBase<IDataStoreImplementationConfiguration>(
            NullLogger<CreateDataStoreEndpointBase<IDataStoreImplementationConfiguration>>.Instance, stores, connections, schema)
    {
        // Why these throw: a cancelled existence check answers before a configuration is made or mapped, so reaching either is the defect this test catches.
        protected override IDataStoreImplementationConfiguration CreateConfiguration(CreateDataStoreRequest request, Guid? connectionId)
            => throw new InvalidOperationException("A cancelled existence check must answer before a configuration is made.");

        protected override DataStoreDetailResponse MapToDetail(IDataStoreImplementationConfiguration savedConfig, CreateDataStoreRequest request)
            => throw new InvalidOperationException("A cancelled existence check must answer before a store is mapped.");
    }

    [Fact]
    public async Task CreatingADataStoreWhoseExistenceReadWasCancelledAnswers499AndCreatesNothing()
    {
        var stores = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);
        stores.Setup(s => s.Get("orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IDataStoreImplementationConfiguration>());
        var endpoint = Factory.Create<CreateProbe>(
            stores.Object,
            new Mock<IConnectionConfigurationProvider>(MockBehavior.Strict).Object,
            new Mock<ISchemaInformationService>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(new CreateDataStoreRequest { Name = "orders", ConnectionName = "warehouse" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledResult.HttpStatus);
    }
}
