using Fdw.Services.Messaging.Configuration;
﻿using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Tests.Shared;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

using Fdw.Services.Data;
namespace Fdw.Services.Messaging.Tests;

/// <summary>
/// Tests for <see cref="AccessRequestService"/> - access-request workflow logic layered on
/// <see cref="IMessageService"/> (for the associated notification message) and
/// <see cref="IDataGateway"/> (for AccessRequest persistence).
/// </summary>
public sealed class AccessRequestServiceTests
{
    // A stub rather than the real provider: this fixture is about what the service does with a
    // gateway, not about how one is supplied.
    private sealed class StubGatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }

    private sealed class StubAccessor : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }

    private sealed record Fixture(AccessRequestService Service, Mock<IDataGateway> Gateway, Mock<IMessageService> MessageService, StubAccessor Accessor);

    private static readonly Guid Tenant = Guid.NewGuid();

    // A manager signed in to a tenant, the way the host's request has them.
    private static void SignIn(Fixture fixture)
    {
        var context = new Mock<IAuthenticationContext>(MockBehavior.Loose);
        context.SetupGet(c => c.IsAuthenticated).Returns(true);
        context.SetupGet(c => c.UserId).Returns(Guid.NewGuid().ToString("D"));
        context.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        context.SetupGet(c => c.IsSystemContext).Returns(false);
        context.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>());
        context.SetupGet(c => c.Permissions).Returns(["access-requests:manage"]);
        fixture.Accessor.Current = context.Object;
    }

    // A signed-in manager and a request whose message is in their tenant, for the tests whose subject is what a decision does and not who may reach the request (the filter itself is
    // proved over two tenants' rows in MessagingTenantReachTests).
    private static void Reaching(Fixture fixture)
    {
        SignIn(fixture);
        var messageId = Guid.NewGuid();
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<AccessRequestPayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<AccessRequestPayload>>.Success([new AccessRequestPayload { Id = Guid.NewGuid(), MessageId = messageId, Status = "Pending" }]));
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<MessagePayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<MessagePayload>>.Success([new MessagePayload { Id = messageId, TenantId = Tenant, MessageType = "AccessRequest", Subject = "s", Status = "New" }]));
    }

    private static Fixture CreateService()
    {
        var gateway = new Mock<IDataGateway>(MockBehavior.Loose);
        var messageService = new Mock<IMessageService>(MockBehavior.Loose);

        var messaging = new Mock<IMessagingConfigurationProvider>(MockBehavior.Loose);
        // Dispatch reads WithoutFilledMembers now (FDW-10803); answer that overload with the by-name setup below.
        messaging
            .Setup(m => m.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((string name, int level, ConfigurationReadOptions options, CancellationToken ct) => messaging.Object.Get(name, ct));
        messaging
            .Setup(m => m.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IMessagingImplementationConfiguration>.Success(
                new MessagingImplementationConfiguration { Name = "Messaging", DataStoreName = "OpsDb", PathName = "msg" }));

        var accessor = new StubAccessor();
        var service = new AccessRequestService(
            NullLogger<AccessRequestService>.Instance, new StubGatewayProvider(gateway.Object), messaging.Object, messageService.Object, accessor, new ExecutionReachStore().Scopes(accessor));
        return new Fixture(service, gateway, messageService, accessor);
    }

    private static CreateAccessRequest MakeRequest()
        => new()
        {
            TenantId = Guid.NewGuid(),
            RequestingUserId = Guid.NewGuid(),
            RequestedResource = "connections:write",
            RequestedPermission = "write",
            Justification = "need it",
        };

    private static MessagePayload MakeMessageDto(Guid id, Guid? senderUserId = null)
        => new() { Id = id, SenderUserId = senderUserId, MessageType = "AccessRequest", Subject = "s", Status = "New" };

    private static void SetupExecuteInt(Mock<IDataGateway> gateway, IGenericResult<int> result)
        => gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);

    // ── RequestAccess ───────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task RequestAccessWithValidRequestCreatesMessageAndAccessRequest()
    {
        var fixture = CreateService();
        var messageId = Guid.NewGuid();
        fixture.MessageService
            .Setup(m => m.CreateMessage(It.IsAny<CreateMessageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<MessagePayload>.Success(MakeMessageDto(messageId)));
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Success(1));

        var result = await fixture.Service.RequestAccess(MakeRequest(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.MessageId.ShouldBe(messageId);
        result.Value!.Status.ShouldBe("Pending");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task RequestAccessWhenMessageServiceFailsWithMessagesPropagatesFailure()
    {
        var fixture = CreateService();
        fixture.MessageService
            .Setup(m => m.CreateMessage(It.IsAny<CreateMessageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<MessagePayload>.Failure(new GenericMessage("message failed")));

        var result = await fixture.Service.RequestAccess(MakeRequest(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("message failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task RequestAccessWhenMessageServiceFailsPassesTheStoreFailureOn()
    {
        var fixture = CreateService();
        fixture.MessageService
            .Setup(m => m.CreateMessage(It.IsAny<CreateMessageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<MessagePayload>.Failure(new Fdw.Messages.GenericMessage("the stand-in call failed")));

        var result = await fixture.Service.RequestAccess(MakeRequest(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Message == "the stand-in call failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task RequestAccessWhenInsertFailsWithMessagesPropagatesFailure()
    {
        var fixture = CreateService();
        fixture.MessageService
            .Setup(m => m.CreateMessage(It.IsAny<CreateMessageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<MessagePayload>.Success(MakeMessageDto(Guid.NewGuid())));
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Failure(new GenericMessage("insert failed")));

        var result = await fixture.Service.RequestAccess(MakeRequest(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("insert failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task RequestAccessWhenInsertFailsPassesTheStoreFailureOn()
    {
        var fixture = CreateService();
        fixture.MessageService
            .Setup(m => m.CreateMessage(It.IsAny<CreateMessageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<MessagePayload>.Success(MakeMessageDto(Guid.NewGuid())));
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Failure(new Fdw.Messages.GenericMessage("the stand-in call failed")));

        var result = await fixture.Service.RequestAccess(MakeRequest(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Message == "the stand-in call failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task RequestAccessWhenMessageServiceThrowsReturnsAccessRequestFailedCode()
    {
        var fixture = CreateService();
        fixture.MessageService
            .Setup(m => m.CreateMessage(It.IsAny<CreateMessageRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var result = await fixture.Service.RequestAccess(MakeRequest(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91000");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task RequestAccessWhenDataGatewayThrowsReturnsAccessRequestFailedCode()
    {
        var fixture = CreateService();
        fixture.MessageService
            .Setup(m => m.CreateMessage(It.IsAny<CreateMessageRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<MessagePayload>.Success(MakeMessageDto(Guid.NewGuid())));
        fixture.Gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var result = await fixture.Service.RequestAccess(MakeRequest(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91000");
    }

    // ── Approve ─────────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ApproveWithExistingRequestReturnsSuccess()
    {
        var fixture = CreateService();
        Reaching(fixture);
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Success(1));

        var result = await fixture.Service.Approve(Guid.NewGuid(), Guid.NewGuid(), "ok", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ApproveWithZeroRowsAffectedReturnsNotFoundFailure()
    {
        var fixture = CreateService();
        Reaching(fixture);
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Success(0));

        var result = await fixture.Service.Approve(Guid.NewGuid(), Guid.NewGuid(), "ok", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31001");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ApproveWhenUpdateFailsWithMessagesPropagatesFailure()
    {
        var fixture = CreateService();
        Reaching(fixture);
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Failure(new GenericMessage("boom")));

        var result = await fixture.Service.Approve(Guid.NewGuid(), Guid.NewGuid(), "ok", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("boom");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ApproveWhenUpdateFailsPassesTheStoreFailureOn()
    {
        var fixture = CreateService();
        Reaching(fixture);
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Failure(new Fdw.Messages.GenericMessage("the stand-in call failed")));

        var result = await fixture.Service.Approve(Guid.NewGuid(), Guid.NewGuid(), "ok", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Message == "the stand-in call failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ApproveWhenGatewayThrowsReturnsAccessRequestFailedCode()
    {
        var fixture = CreateService();
        Reaching(fixture);
        fixture.Gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var result = await fixture.Service.Approve(Guid.NewGuid(), Guid.NewGuid(), "ok", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91000");
    }

    // ── Deny ────────────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task DenyWithExistingRequestReturnsSuccess()
    {
        var fixture = CreateService();
        Reaching(fixture);
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Success(1));

        var result = await fixture.Service.Deny(Guid.NewGuid(), Guid.NewGuid(), "no", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task DenyWithZeroRowsAffectedReturnsNotFoundFailure()
    {
        var fixture = CreateService();
        Reaching(fixture);
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Success(0));

        var result = await fixture.Service.Deny(Guid.NewGuid(), Guid.NewGuid(), "no", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-31001");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task DenyWhenUpdateFailsWithMessagesPropagatesFailure()
    {
        var fixture = CreateService();
        Reaching(fixture);
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Failure(new GenericMessage("boom")));

        var result = await fixture.Service.Deny(Guid.NewGuid(), Guid.NewGuid(), "no", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("boom");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task DenyWhenUpdateFailsPassesTheStoreFailureOn()
    {
        var fixture = CreateService();
        Reaching(fixture);
        SetupExecuteInt(fixture.Gateway, GenericResult<int>.Failure(new Fdw.Messages.GenericMessage("the stand-in call failed")));

        var result = await fixture.Service.Deny(Guid.NewGuid(), Guid.NewGuid(), "no", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Message == "the stand-in call failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task DenyWhenGatewayThrowsReturnsAccessRequestFailedCode()
    {
        var fixture = CreateService();
        Reaching(fixture);
        fixture.Gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var result = await fixture.Service.Deny(Guid.NewGuid(), Guid.NewGuid(), "no", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91000");
    }

    // ── GetPending ──────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPendingWhenQueryFailsWithMessagesPropagatesFailure()
    {
        var fixture = CreateService();
        SignIn(fixture);
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<AccessRequestPayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<AccessRequestPayload>>.Failure(new GenericMessage("boom")));

        var result = await fixture.Service.GetPending(Tenant, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("boom");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPendingWhenQueryFailsPassesTheStoreFailureOn()
    {
        var fixture = CreateService();
        SignIn(fixture);
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<AccessRequestPayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<AccessRequestPayload>>.Failure(new Fdw.Messages.GenericMessage("the stand-in call failed")));

        var result = await fixture.Service.GetPending(Tenant, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Message == "the stand-in call failed");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPendingWhenValueIsNullReturnsAccessRequestFailedCode()
    {
        var fixture = CreateService();
        SignIn(fixture);
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<AccessRequestPayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<AccessRequestPayload>>.Success(null!));

        var result = await fixture.Service.GetPending(Tenant, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91000");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetPendingWhenGatewayThrowsReturnsAccessRequestFailedCode()
    {
        var fixture = CreateService();
        SignIn(fixture);
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<AccessRequestPayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var result = await fixture.Service.GetPending(Tenant, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91000");
    }

    // ── GetForUser ──────────────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Api")]
    public async Task GetForUserWithNoMessagesReturnsEmptyList()
    {
        var fixture = CreateService();
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<MessagePayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<MessagePayload>>.Success(Array.Empty<MessagePayload>()));

        var result = await fixture.Service.GetForUser(Guid.NewGuid(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task GetForUserAggregatesAccessRequestsAcrossMessages()
    {
        var fixture = CreateService();
        var userId = Guid.NewGuid();
        var messageId1 = Guid.NewGuid();
        var messageId2 = Guid.NewGuid();
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<MessagePayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<MessagePayload>>.Success(
            [
                MakeMessageDto(messageId1, userId),
                MakeMessageDto(messageId2, userId)
            ]));
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<AccessRequestPayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand cmd, DataStoreTarget target, CancellationToken ct) =>
                GenericResult<IEnumerable<AccessRequestPayload>>.Success([new AccessRequestPayload { Id = Guid.NewGuid() }]));

        var result = await fixture.Service.GetForUser(userId, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value!.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetForUserWhenMessageQueryFailsPropagatesFailure()
    {
        var fixture = CreateService();
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<MessagePayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<MessagePayload>>.Failure(new GenericMessage("boom")));

        var result = await fixture.Service.GetForUser(Guid.NewGuid(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("boom");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetForUserWhenAccessRequestQueryFailsPropagatesFailure()
    {
        var fixture = CreateService();
        var userId = Guid.NewGuid();
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<MessagePayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<MessagePayload>>.Success([MakeMessageDto(Guid.NewGuid(), userId)]));
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<AccessRequestPayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<AccessRequestPayload>>.Failure(new GenericMessage("ar boom")));

        var result = await fixture.Service.GetForUser(userId, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("ar boom");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task GetForUserWhenGatewayThrowsReturnsAccessRequestFailedCode()
    {
        var fixture = CreateService();
        fixture.Gateway
            .Setup(g => g.Execute<IEnumerable<MessagePayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var result = await fixture.Service.GetForUser(Guid.NewGuid(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == "MESSAGING-91000");
    }
}
