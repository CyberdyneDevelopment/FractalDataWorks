using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Agents.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Agents.Tests;

/// <summary>
/// The agent actions of several tenants held in memory behind the configuration gateway, with the filter of every command read and applied to the rows (a mock that answers a fixed list cannot show that
/// a read carries the caller's tenant). The service under test is the real one; the callers are signed in with a tenant, as the host's requests are.
/// </summary>
internal sealed class AgentActionRowsStore
{
    private readonly object _gate = new();

    private sealed class StubAccessor : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }

    /// <summary>Initializes a new instance of the <see cref="AgentActionRowsStore"/> class.</summary>
    public AgentActionRowsStore()
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Loose);
        gateway
            .Setup(g => g.Execute<IEnumerable<AgentActionRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Locked(() => ReadAnswer ?? Result<IEnumerable<AgentActionRecord>>.Succeeded(Matching(command))));
        gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Locked(() => WriteAnswer ?? Update(command)));

        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Loose);
        gateways
            .Setup(p => p.Get(It.IsAny<string>()))
            .Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));

        var accessor = new StubAccessor();
        Accessor = accessor;
        Service = new AgentActionService(gateways.Object, accessor, new ExecutionReachStore().Scopes(accessor), NullLogger<AgentActionService>.Instance);
    }

    /// <summary>Gets the rows of <c>agent.AgentAction</c>.</summary>
    public List<AgentActionRecord> Actions { get; } = [];

    /// <summary>Gets or sets what every read answers; null answers with the rows the filter matches.</summary>
    public Result<IEnumerable<AgentActionRecord>>? ReadAnswer { get; set; }

    /// <summary>Gets or sets what every write answers, changing no row; null changes the rows the filter matches.</summary>
    public Result<int>? WriteAnswer { get; set; }

    /// <summary>Gets the real agent action service over these rows.</summary>
    public AgentActionService Service { get; }

    private StubAccessor Accessor { get; }

    /// <summary>Signs in a person acting in a tenant, holding the rights named.</summary>
    /// <param name="tenantId">The tenant they act in, or null for a caller with none.</param>
    /// <param name="permissions">The rights they hold.</param>
    public void SignIn(Guid? tenantId, params string[] permissions)
    {
        var context = new Mock<IAuthenticationContext>(MockBehavior.Loose);
        context.SetupGet(c => c.IsAuthenticated).Returns(true);
        context.SetupGet(c => c.UserId).Returns(Guid.NewGuid().ToString("D"));
        context.SetupGet(c => c.ActiveTenantId).Returns(tenantId);
        context.SetupGet(c => c.IsSystemContext).Returns(false);
        context.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>());
        context.SetupGet(c => c.Permissions).Returns(permissions);
        Accessor.Current = context.Object;
    }

    /// <summary>Signs everyone out.</summary>
    public void SignOut() => Accessor.Current = null;

    /// <summary>Adds a pending agent action.</summary>
    /// <param name="tenantId">The tenant it was queued in.</param>
    /// <returns>The row.</returns>
    public AgentActionRecord Pending(Guid tenantId)
    {
        var action = new AgentActionRecord
        {
            Id = Guid.NewGuid(),
            AgentKeyId = 1,
            AgentLabel = "agent",
            UserId = "user",
            Route = "/data-sets",
            Method = "POST",
            Status = "Pending",
            RequestedAt = DateTimeOffset.UtcNow,
            TenantId = tenantId,
        };
        Actions.Add(action);
        return action;
    }

    private T Locked<T>(Func<T> read)
    {
        lock (_gate)
            return read();
    }

    private IEnumerable<AgentActionRecord> Matching(IDataCommand command)
        => [.. Actions.Where(row => Matches(row, FilterOf(command)))];

    private Result<int> Update(IDataCommand command)
    {
        var matched = Matching(command).ToList();
        var data = command.GetType().GetProperty("Data")?.GetValue(command) ?? throw new InvalidOperationException("An update with no data.");
        foreach (var row in matched)
        {
            foreach (var property in data.GetType().GetProperties())
            {
                if (row.GetType().GetProperty(property.Name) is { CanWrite: true } held)
                    held.SetValue(row, property.GetValue(data));
            }
        }

        return Result<int>.Succeeded(matched.Count);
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
