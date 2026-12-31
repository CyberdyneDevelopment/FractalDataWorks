using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Tests.Shared;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Fdw.Services.Messaging.Configuration;
using Fdw.Services.Messaging.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Messaging.Tests;

/// <summary>
/// FDW-6830: a cancel at the cursor read of a paged message query is passed up whole. It is not the "paging cursor not found" failure: the caller sees
/// Status.IsFailure false and the cancelled result code.
/// </summary>
public sealed class MessageServiceCancelTests
{
    private sealed class StubGatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static MessageService ServiceWhoseGatewayCancels()
    {
        var gateway = new Mock<IDataGateway>(MockBehavior.Strict);
        gateway
            .Setup(g => g.Execute<IEnumerable<MessagePayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<IEnumerable<MessagePayload>>());

        var messaging = new Mock<IMessagingConfigurationProvider>(MockBehavior.Strict);
        messaging
            .Setup(m => m.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IMessagingImplementationConfiguration>.Succeeded(new MessagingImplementationConfiguration { Name = "Messaging", DataStoreName = "OpsDb", PathName = "msg" }));

        // Why a signed-in caller: the cursor is read through the by-id path, which reads a message only for the person it is addressed to in a tenant
        // they reach (FDW-8429), so without one the read is refused before the gateway is asked. Mock.Of for the hub: it is not an FDW contract
        // that returns a result, and the cursor read never reaches it.
        var context = new Mock<IAuthenticationContext>();
        context.SetupGet(c => c.IsAuthenticated).Returns(true);
        context.SetupGet(c => c.UserId).Returns(Guid.NewGuid().ToString("D"));
        context.SetupGet(c => c.ActiveTenantId).Returns(Guid.NewGuid());
        context.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>());
        context.SetupGet(c => c.Permissions).Returns([]);
        var accessor = Mock.Of<IAuthenticationContextAccessor>(a => a.Current == context.Object);
        return new MessageService(
            NullLogger<MessageService>.Instance,
            new StubGatewayProvider(gateway.Object),
            messaging.Object,
            Mock.Of<IHubContext<MessageHub, IMessageHubClient>>(),
            accessor,
            new ExecutionReachStore().Scopes(accessor));
    }

    [Fact]
    public async Task PagingFromACursorWhoseReadWasCancelledPassesTheCancelUp()
    {
        var service = ServiceWhoseGatewayCancels();

        var result = await service.GetMessages(
            new MessageQuery { UserId = Guid.NewGuid(), After = Guid.NewGuid(), Take = 20 },
            TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task PagingBackFromACursorWhoseReadWasCancelledPassesTheCancelUp()
    {
        var service = ServiceWhoseGatewayCancels();

        var result = await service.GetMessages(
            new MessageQuery { UserId = Guid.NewGuid(), Before = Guid.NewGuid(), Take = 20 },
            TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
