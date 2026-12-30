using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Agents.Abstractions;
using Fdw.Services.Agents.Logging;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Services.Agents;

/// <summary>
/// Implementation of <see cref="IAgentActionService"/> using IDataGateway for persistence. Every operation is answered in the tenants the caller reaches
/// (<see cref="IExecutionTenantScopes.ToReachRows"/>): an action of a tenant the caller does not reach answers as a missing one.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class AgentActionService : IAgentActionService
{
    private readonly IConfigurationGatewayProvider _configurationGateways;

    private static string PlatformConfigurationConnection => PlatformConnection.Name;

    // The platform's own rows are read through the configuration gateway onto that store, never the request-facing
    // Main gateway (FDW-1068): Main runs whatever data store a request names, and these rows are not a request's to name.
    private IDataGateway Gateway
    {
        get
        {
            var found = _configurationGateways.Get(PlatformConfigurationConnection);
            return found.HasSucceeded(out var foundValue) && foundValue is { } gateway
                ? gateway
                : throw new InvalidOperationException(
                    $"No configuration gateway is available for connection '{PlatformConfigurationConnection}'. It must be declared in the host's configurationSchema.json. Reason: {found.NoValueReason().Message}",
                    new UnsuccessfulResultException(found.PassUp()));
        }
    }
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IExecutionTenantScopes _scopes;
    private readonly ILogger<AgentActionService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentActionService"/> class.
    /// </summary>
    public AgentActionService(
        IConfigurationGatewayProvider configurationGateways,
        IAuthenticationContextAccessor authContext,
        IExecutionTenantScopes scopes,
        ILogger<AgentActionService>? logger)
    {
        _configurationGateways = configurationGateways;
        _authContext = authContext;
        _scopes = scopes;
        _logger = logger ?? NullLogger<AgentActionService>.Instance;
    }

    // The tenants the caller reaches, the way every operations read takes them (IExecutionTenantScopes.ToReachRows). A caller with no signed-in person or no tenant is refused with a
    // coded failure: there is no tenant to answer for, and an answer without one would be every tenant's.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ExecutionTenantScope>> CallerScope(string operation, CancellationToken cancellationToken)
    {
        if (_authContext.Current is not { IsAuthenticated: true } context || context.ActiveTenantId is null)
        {
            return Failure.From(AgentActionLog<AgentActionService>.AgentActionCallerRequired(_logger, operation));
        }

        return await _scopes.ToReachRows(context, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AgentActionRecord>>> List(
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        AgentActionLog<AgentActionService>.ListingAgentActions(_logger, status ?? LogPlaceholders.Null);

        var scope = await CallerScope("list", cancellationToken).ConfigureAwait(false);
        if (!scope.HasSucceeded(out var scopeValue) || scopeValue is null)
        {
            return scope.PassUp<IReadOnlyList<AgentActionRecord>>();
        }

        if (scopeValue.ReachesNothing)
        {
            AgentActionLog<AgentActionService>.AgentActionsListed(_logger, 0);
            return Result<IReadOnlyList<AgentActionRecord>>.Succeeded([]);
        }

        var builder = DataQuery.From<AgentActionRecord>(PlatformConfigurationConnection, "agent", "AgentAction");

        if (scopeValue.TenantTerm() is { } reached)
        {
            builder = builder.Where(reached.PropertyName, reached.Operator, reached.Value);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            builder = builder.Where("Status", status);
        }

        var command = builder.OrderByDescending("RequestedAt").Build();
        var result = await Gateway.Execute<IEnumerable<AgentActionRecord>>(command, cancellationToken)
            .ConfigureAwait(false);

        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (result.IsCancelled)
        {
            return result.PassUp<IReadOnlyList<AgentActionRecord>>();
        }

        if (!result.HasSucceeded(out var resultValue))
        {
            return result.Caused(AgentActionLog<AgentActionService>.ListFailed(_logger, result.FailureReason().Message)).PassUp<IReadOnlyList<AgentActionRecord>>();
        }

        var actions = resultValue!.ToList();
        AgentActionLog<AgentActionService>.AgentActionsListed(_logger, actions.Count);
        return Result<IReadOnlyList<AgentActionRecord>>.Succeeded(actions);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AgentActionRecord>> Get(
        Guid actionId,
        CancellationToken cancellationToken = default)
    {
        AgentActionLog<AgentActionService>.FetchingAgentAction(_logger, actionId);

        var scope = await CallerScope("get", cancellationToken).ConfigureAwait(false);
        if (!scope.HasSucceeded(out var scopeValue) || scopeValue is null)
        {
            return scope.PassUp<AgentActionRecord>();
        }

        return await Get(actionId, scopeValue, cancellationToken).ConfigureAwait(false);
    }

    // The action when it is in a tenant the caller reaches; an action that does not exist and one in a tenant the caller does not reach answer the same not found.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<AgentActionRecord>> Get(Guid actionId, ExecutionTenantScope scope, CancellationToken cancellationToken)
    {
        if (scope.ReachesNothing)
        {
            return Failure.From(AgentActionLog<AgentActionService>.AgentActionNotFound(_logger, actionId));
        }

        var builder = DataQuery.From<AgentActionRecord>(PlatformConfigurationConnection, "agent", "AgentAction")
            .Where("Id", actionId);

        if (scope.TenantTerm() is { } reached)
        {
            builder = builder.Where(reached.PropertyName, reached.Operator, reached.Value);
        }

        var result = await Gateway.Execute<IEnumerable<AgentActionRecord>>(builder.Build(), cancellationToken)
            .ConfigureAwait(false);

        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (result.IsCancelled)
        {
            return result.PassUp<AgentActionRecord>();
        }

        if (!result.HasSucceeded(out var resultValue))
        {
            return result.Caused(AgentActionLog<AgentActionService>.FetchFailed(_logger, actionId, result.FailureReason().Message)).PassUp<AgentActionRecord>();
        }

        var action = resultValue!.FirstOrDefault();
        if (action is null)
        {
            return Failure.From(AgentActionLog<AgentActionService>.AgentActionNotFound(_logger, actionId));
        }

        AgentActionLog<AgentActionService>.AgentActionRetrieved(_logger, actionId);
        return Result<AgentActionRecord>.Succeeded(action);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Approve(
        Guid actionId,
        string reviewedBy,
        CancellationToken cancellationToken = default)
    {
        return Review(actionId, "Approved", reviewedBy, cancellationToken);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Deny(
        Guid actionId,
        string reviewedBy,
        CancellationToken cancellationToken = default)
    {
        return Review(actionId, "Denied", reviewedBy, cancellationToken);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Review(
        Guid actionId,
        string newStatus,
        string reviewedBy,
        CancellationToken cancellationToken)
    {
        AgentActionLog<AgentActionService>.ReviewingAgentAction(_logger, actionId, newStatus);

        var scope = await CallerScope("review", cancellationToken).ConfigureAwait(false);
        if (!scope.HasSucceeded(out var scopeValue) || scopeValue is null)
        {
            return scope.PassUp();
        }

        var getResult = await Get(actionId, scopeValue, cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (getResult.IsCancelled)
            return getResult.WithoutValue();

        if (!getResult.HasSucceeded(out var getResultValue))
        {
            return getResult.Caused(AgentActionLog<AgentActionService>.ReviewTargetNotFound(_logger, actionId)).PassUp();
        }

        var existing = getResultValue!;
        if (!string.Equals(existing.Status, "Pending", StringComparison.Ordinal))
        {
            return Failure.From(AgentActionLog<AgentActionService>.ActionAlreadyReviewed(_logger, actionId, existing.Status));
        }

        existing.Status = newStatus;
        existing.ReviewedAt = DateTimeOffset.UtcNow;
        existing.ReviewedBy = reviewedBy;

        // Only what the review changes: the record was read with the fields a plain read returns, so writing it back whole would set any withheld field to
        // its default (FDW-8698).
        var updateCommand = new UpdateCommandBuilder<AgentActionRecord>("AgentAction")
            .Sets(nameof(existing.Status), nameof(existing.ReviewedAt), nameof(existing.ReviewedBy))
            .DataStore(PlatformConfigurationConnection)
            .Path("agent")
            .Where("Id", actionId);

        // The same term the read took, so the update cannot change a row of a tenant the caller does not reach.
        if (scopeValue.TenantTerm() is { } reached)
        {
            updateCommand = updateCommand.Where(reached.PropertyName, reached.Operator, reached.Value);
        }

        var result = await Gateway.Execute<int>(updateCommand.Value(existing), cancellationToken).ConfigureAwait(false);

        // A cancel passes up whole, never as the failure below (FDW-6830). Why IsCancelled (FDW-8212): "neither succeeded nor failed" is also a
        // None in 2.0, and WithoutValue turns a None into a success.
        if (result.IsCancelled)
        {
            return result.WithoutValue();
        }

        if (result.IsFailure)
        {
            return result.Caused(AgentActionLog<AgentActionService>.ReviewFailed(_logger, actionId, newStatus, result.FailureReason().Message)).PassUp();
        }

        AgentActionLog<AgentActionService>.AgentActionReviewed(_logger, actionId, newStatus, reviewedBy);
        return Result.Succeeded();
    }
}
