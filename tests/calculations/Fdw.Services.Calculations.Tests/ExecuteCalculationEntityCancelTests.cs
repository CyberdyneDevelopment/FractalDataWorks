using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Calculations.Endpoints.CalculationEntities;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Calculations.Tests;

/// <summary>
/// FDW-6830: executing a calculation entity answers a cancelled read of the entity as the HTTP cancel (499), not as the
/// "not found" it used to turn every non-success read into.
/// </summary>
public sealed class ExecuteCalculationEntityCancelTests
{
    private const int CancelledStatus = 499;

    private static readonly Guid EntityId = Guid.Parse("cccccccc-0000-0000-0000-0000000000c1");

    private sealed class ExecuteEntity(ICalculationEntityService service, IDataGatewayProvider dataGateways)
        : ExecuteCalculationEntityEndpointBase(service, dataGateways)
    {
        public override void Configure()
        {
        }
    }

    // Why: the endpoint reads FastEndpoints' own Logger, which resolves from the request services.
    private static Action<DefaultHttpContext> Logging()
        => ctx => ctx.AddTestServices(s =>
        {
            s.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
            s.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        });

    [Fact]
    public async Task ACancelledReadOfTheEntityAnswersCancelledNotNotFound()
    {
        var service = new Mock<ICalculationEntityService>(MockBehavior.Strict);
        service.Setup(s => s.GetCalculationById(EntityId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<ICalculationEntity>());
        var endpoint = Factory.Create<ExecuteEntity>(Logging(), service.Object, new Mock<IDataGatewayProvider>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(new ExecuteCalculationEntityRequest { Id = EntityId }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
        service.VerifyAll();
    }
}
