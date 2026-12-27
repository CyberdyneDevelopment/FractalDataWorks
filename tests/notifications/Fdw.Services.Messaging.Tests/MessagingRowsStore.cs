using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Fdw.Services.Messaging.Configuration;
using Fdw.Services.Messaging.Hubs;
using Fdw.Tests.Shared;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Messaging.Tests;

/// <summary>
/// The messages and access requests of several tenants held in memory behind the data gateway, with the filter of every command read and applied to the rows (a mock that answers a fixed list cannot
/// show that a read carries the caller's tenant and recipient). The services under test are the real ones; the callers are signed in with a tenant, as the host's requests are.
/// </summary>
internal sealed class MessagingRowsStore
{
    private readonly object _gate = new();

    private sealed class StubGatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }

    private sealed class StubAccessor : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }

    /// <summary>Initializes a new instance of the <see cref="MessagingRowsStore"/> class.</summary>
    public MessagingRowsStore()
    {
        var gateway = new Mock<IDataGateway>(MockBehavior.Loose);
        gateway
            .Setup(g => g.Execute<IEnumerable<MessagePayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Locked(() => GenericResult<IEnumerable<MessagePayload>>.Success(Matching(Messages, command))));
        gateway
            .Setup(g => g.Execute<IEnumerable<AccessRequestPayload>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Locked(() => GenericResult<IEnumerable<AccessRequestPayload>>.Success(Matching(Requests, command))));
        gateway
            .Setup(g => g.Execute<IEnumerable<AlertActionRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<AlertActionRow>>.Success([]));
        gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget target, CancellationToken _) => Locked(() => Update(command, target)));

        var messaging = new Mock<IMessagingConfigurationProvider>(MockBehavior.Loose);
        // Dispatch reads WithoutFilledMembers now (FDW-10803); answer that overload with the by-name setup below.
        messaging
            .Setup(m => m.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((string name, int level, ConfigurationReadOptions options, CancellationToken ct) => messaging.Object.Get(name, ct));
        messaging
            .Setup(m => m.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IMessagingImplementationConfiguration>.Success(
                new MessagingImplementationConfiguration { Name = "Messaging", DataStoreName = "OpsDb", PathName = "msg" }));

        var client = new Mock<IMessageHubClient>();
        var clients = new Mock<IHubClients<IMessageHubClient>>();
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns(client.Object);
        var hubContext = new Mock<IHubContext<MessageHub, IMessageHubClient>>();
        hubContext.SetupGet(h => h.Clients).Returns(clients.Object);

        var accessor = new StubAccessor();
        Accessor = accessor;
        var scopes = new ExecutionReachStore().Scopes(accessor);
        Messaging = new MessageService(NullLogger<MessageService>.Instance, new StubGatewayProvider(gateway.Object), messaging.Object, hubContext.Object, accessor, scopes);
        AccessRequests = new AccessRequestService(
            NullLogger<AccessRequestService>.Instance, new StubGatewayProvider(gateway.Object), messaging.Object, new Mock<IMessageService>().Object, accessor, scopes);
    }

    /// <summary>Gets the rows of <c>msg.Message</c>.</summary>
    public List<MessagePayload> Messages { get; } = [];

    /// <summary>Gets the rows of <c>msg.AccessRequest</c>.</summary>
    public List<AccessRequestPayload> Requests { get; } = [];

    /// <summary>Gets the real message service over these rows.</summary>
    public MessageService Messaging { get; }

    /// <summary>Gets the real access request service over these rows.</summary>
    public AccessRequestService AccessRequests { get; }

    private StubAccessor Accessor { get; }

    /// <summary>Signs in a person acting in a tenant, holding the rights named.</summary>
    /// <param name="userId">The signed-in person.</param>
    /// <param name="tenantId">The tenant they act in, or null for a caller with none.</param>
    /// <param name="permissions">The rights they hold.</param>
    public void SignIn(Guid userId, Guid? tenantId, params string[] permissions)
    {
        var context = new Mock<IAuthenticationContext>(MockBehavior.Loose);
        context.SetupGet(c => c.IsAuthenticated).Returns(true);
        context.SetupGet(c => c.UserId).Returns(userId.ToString("D"));
        context.SetupGet(c => c.ActiveTenantId).Returns(tenantId);
        context.SetupGet(c => c.IsSystemContext).Returns(false);
        context.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>());
        context.SetupGet(c => c.Permissions).Returns(permissions);
        Accessor.Current = context.Object;
    }

    /// <summary>Signs everyone out.</summary>
    public void SignOut() => Accessor.Current = null;

    /// <summary>Adds a message.</summary>
    /// <param name="tenantId">The tenant it is in.</param>
    /// <param name="recipientUserId">The person it is addressed to.</param>
    /// <param name="type">Its message type.</param>
    /// <returns>The row.</returns>
    public MessagePayload Message(Guid tenantId, Guid? recipientUserId, string type = "Info")
    {
        var message = new MessagePayload
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            RecipientUserId = recipientUserId,
            MessageType = type,
            Severity = "Info",
            Subject = "subject",
            Status = "New",
            CreatedAt = DateTime.UtcNow,
        };
        Messages.Add(message);
        return message;
    }

    /// <summary>Adds a pending access request, with the message that carries its tenant.</summary>
    /// <param name="tenantId">The tenant its message is in.</param>
    /// <returns>The request row.</returns>
    public AccessRequestPayload PendingRequest(Guid tenantId)
    {
        var message = Message(tenantId, null, "AccessRequest");
        var request = new AccessRequestPayload
        {
            Id = Guid.NewGuid(),
            MessageId = message.Id,
            RequestedResource = "orders",
            RequestedPermission = "orders:read",
            Status = "Pending",
            CreatedAt = DateTime.UtcNow,
        };
        Requests.Add(request);
        return request;
    }

    private T Locked<T>(Func<T> read)
    {
        lock (_gate)
            return read();
    }

    private static IEnumerable<T> Matching<T>(IEnumerable<T> rows, IDataCommand command)
        where T : class
        => [.. rows.Where(row => Matches(row, FilterOf(command)))];

    private IGenericResult<int> Update(IDataCommand command, DataStoreTarget target)
    {
        var matched = target.Container switch
        {
            "Message" => Matching(Messages, command).Cast<object>().ToList(),
            "AccessRequest" => Matching(Requests, command).Cast<object>().ToList(),
            _ => throw new InvalidOperationException($"No table '{target.Container}' is held here."),
        };

        var data = command.GetType().GetProperty("Data")?.GetValue(command) ?? throw new InvalidOperationException("An update with no data.");
        foreach (var row in matched)
        {
            foreach (var property in data.GetType().GetProperties())
            {
                if (row.GetType().GetProperty(property.Name) is { CanWrite: true } held)
                    held.SetValue(row, property.GetValue(data));
            }
        }

        return GenericResult<int>.Success(matched.Count);
    }

    private static IFilterExpression? FilterOf(IDataCommand command) => command.GetType().GetProperty("Filter")?.GetValue(command) as IFilterExpression;

    private static bool Matches(object row, IFilterExpression? filter) => filter?.Root is not { } root || Holds(row, root);

    private static bool Holds(object row, IFilterNode node) => node switch
    {
        FilterGroup group => group.Operator == LogicalOperator.And ? group.Nodes.All(inner => Holds(row, inner)) : group.Nodes.Any(inner => Holds(row, inner)),
        FilterCondition condition => Compare(row.GetType().GetProperty(condition.PropertyName)!.GetValue(row), condition.Value, condition.Operator.Name),
        _ => throw new InvalidOperationException("A filter node this store does not read."),
    };

    private static bool Compare(object? held, object? wanted, string @operator) => @operator switch
    {
        "Equal" => Equals(held, wanted),
        "NotEqual" => !Equals(held, wanted),
        "In" => wanted is IEnumerable values && values.Cast<object?>().Any(value => Equals(held, value)),
        _ => throw new InvalidOperationException($"An operator '{@operator}' this store does not read."),
    };
}
