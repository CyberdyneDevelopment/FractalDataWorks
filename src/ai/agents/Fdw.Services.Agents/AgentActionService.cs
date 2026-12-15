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
    private IDataGateway Gateway => _configurationGateways.Get(PlatformConfigurationConnection) is { IsSuccess: true, Value: { } gateway }
        ? gateway
        : throw new InvalidOperationException(
            $"No configuration gateway is available for connection '{PlatformConfigurationConnection}'. It must be declared in the host's configurationSchema.json.");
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
    private async Task<IGenericResult<ExecutionTenantScope>> CallerScope(string operation, CancellationToken cancellationToken)
    {
        if (_authContext.Current is not { IsAuthenticated: true } context || context.ActiveTenantId is null)
        {
            return GenericResult<ExecutionTenantScope>.Failure(AgentActionLog.AgentActionCallerRequired(_logger, operation));
        }

        return await _scopes.ToReachRows(context, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<AgentActionRecord>>> List(
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        AgentActionLog.ListingAgentActions(_logger, status ?? LogPlaceholders.Null);

        var scope = await CallerScope("list", cancellationToken).ConfigureAwait(false);
        if (!scope.IsSuccess)
        {
            return scope.ToNewResult<IReadOnlyList<AgentActionRecord>>();
        }

        if (scope.Value!.ReachesNothing)
        {
            AgentActionLog.AgentActionsListed(_logger, 0);
            return GenericResult<IReadOnlyList<AgentActionRecord>>.Success([]);
        }

        var builder = DataQuery.From<AgentActionRecord>(PlatformConfigurationConnection, "agent", "AgentAction");

        if (scope.Value.TenantTerm() is { } reached)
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

        if (!result.IsSuccess)
        {
            return GenericResult<IReadOnlyList<AgentActionRecord>>.Failure(
                AgentActionLog.ListFailed(_logger, result.FailureReason().Message));
        }

        var actions = result.Value!.ToList();
        AgentActionLog.AgentActionsListed(_logger, actions.Count);
        return GenericResult<IReadOnlyList<AgentActionRecord>>.Success(actions);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<AgentActionRecord>> Get(
        Guid actionId,
        CancellationToken cancellationToken = default)
    {
        AgentActionLog.FetchingAgentAction(_logger, actionId);

        var scope = await CallerScope("get", cancellationToken).ConfigureAwait(false);
        if (!scope.IsSuccess)
        {
            return scope.ToNewResult<AgentActionRecord>();
        }

        return await Get(actionId, scope.Value!, cancellationToken).ConfigureAwait(false);
    }

    // The action when it is in a tenant the caller reaches; an action that does not exist and one in a tenant the caller does not reach answer the same not found.
    private async Task<IGenericResult<AgentActionRecord>> Get(Guid actionId, ExecutionTenantScope scope, CancellationToken cancellationToken)
    {
        if (scope.ReachesNothing)
        {
            return GenericResult<AgentActionRecord>.Failure(AgentActionLog.AgentActionNotFound(_logger, actionId));
        }

        var builder = DataQuery.From<AgentActionRecord>(PlatformConfigurationConnection, "agent", "AgentAction")
            .Where("Id", actionId);

        if (scope.TenantTerm() is { } reached)
        {
            builder = builder.Where(reached.PropertyName, reached.Operator, reached.Value);
        }

        var result = await Gateway.Execute<IEnumerable<AgentActionRecord>>(builder.Build(), cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            return GenericResult<AgentActionRecord>.Failure(
                AgentActionLog.FetchFailed(_logger, actionId, result.FailureReason().Message));
        }

        var action = result.Value!.FirstOrDefault();
        if (action is null)
        {
            return GenericResult<AgentActionRecord>.Failure(
                AgentActionLog.AgentActionNotFound(_logger, actionId));
        }

        AgentActionLog.AgentActionRetrieved(_logger, actionId);
        return GenericResult<AgentActionRecord>.Success(action);
    }

    /// <inheritdoc />
    public Task<IGenericResult> Approve(
        Guid actionId,
        string reviewedBy,
        CancellationToken cancellationToken = default)
    {
        return Review(actionId, "Approved", reviewedBy, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IGenericResult> Deny(
        Guid actionId,
        string reviewedBy,
        CancellationToken cancellationToken = default)
    {
        return Review(actionId, "Denied", reviewedBy, cancellationToken);
    }

    private async Task<IGenericResult> Review(
        Guid actionId,
        string newStatus,
        string reviewedBy,
        CancellationToken cancellationToken)
    {
        AgentActionLog.ReviewingAgentAction(_logger, actionId, newStatus);

        var scope = await CallerScope("review", cancellationToken).ConfigureAwait(false);
        if (!scope.IsSuccess)
        {
            return scope;
        }

        var getResult = await Get(actionId, scope.Value!, cancellationToken).ConfigureAwait(false);
        if (!getResult.IsSuccess)
        {
            return GenericResult.Failure(
                AgentActionLog.ReviewTargetNotFound(_logger, actionId));
        }

        var existing = getResult.Value!;
        if (!string.Equals(existing.Status, "Pending", StringComparison.Ordinal))
        {
            return GenericResult.Failure(
                AgentActionLog.ActionAlreadyReviewed(_logger, actionId, existing.Status));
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
        if (scope.Value!.TenantTerm() is { } reached)
        {
            updateCommand = updateCommand.Where(reached.PropertyName, reached.Operator, reached.Value);
        }

        var result = await Gateway.Execute<int>(updateCommand.Value(existing), cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            return GenericResult.Failure(
                AgentActionLog.ReviewFailed(_logger, actionId, newStatus, result.FailureReason().Message));
        }

        AgentActionLog.AgentActionReviewed(_logger, actionId, newStatus, reviewedBy);
        return GenericResult.Success();
    }
}
