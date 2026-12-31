using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Messaging.Endpoints;
using Fdw.Services.Messaging.Endpoints.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Messaging.Tests;

/// <summary>
/// FDW-6830: a read of one message that was cancelled answers the HTTP cancel (499), and a read that failed answers the failure's own status (FDW-10712); neither is a not-found (404).
/// </summary>
public sealed class GetMessageEndpointCancelTests
{
    private sealed class GetMessage(IMessageService service) : GetMessageEndpointBase(service, NullLogger<GetMessageEndpointBase>.Instance)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    [Fact]
    public async Task GettingAMessageWhoseReadWasCancelledAnswersCancelled()
    {
        var id = Guid.NewGuid();
        var service = new Mock<IMessageService>(MockBehavior.Strict);
        service.Setup(s => s.GetMessage(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<MessagePayload>());
        var endpoint = Factory.Create<GetMessage>(service.Object);

        await endpoint.HandleAsync(new MessageIdRequest { Id = id }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(499);
    }

    [Fact]
    public async Task GettingAMessageTheStoreCouldNotReadAnswersTheStoresFailure()
    {
        var id = Guid.NewGuid();
        var service = new Mock<IMessageService>(MockBehavior.Strict);
        service.Setup(s => s.GetMessage(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the store did not answer", "TEST-71000", "Test")));
        var endpoint = Factory.Create<GetMessage>(service.Object);

        await endpoint.HandleAsync(new MessageIdRequest { Id = id }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
    }
}
