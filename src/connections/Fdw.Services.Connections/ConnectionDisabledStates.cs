using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Caching;
using Fdw.Conventions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>
/// Keeps the disabled state of connections in <c>conn.ConnectionDisabled</c> (FDW-3951), one current row per connection.
/// </summary>
/// <remarks>
/// <para>
/// Every command a host runs on a connection asks for its state first.
/// The state a command is admitted on is kept in the configuration gateway's cache for <see cref="StateKeptFor"/> and no longer: under the
/// caller's own partition, as every read the gateway keeps is, so what one caller was told is never told to another. A disable or an enable
/// saved through this host's gateway drops the kept state at once, and the next command reads the store. A disable written by another host
/// (the ETL host, say) is seen here when the kept read ends, within <see cref="StateKeptFor"/> and sooner when the cache change tokens of
/// that host are read first (FDW-4782). A read that failed is never kept: the command it was for is refused, and the next reads the store.
/// </para>
/// <para>
/// A disable and an enable read the current row from the store every time, as before. Disabling and enabling save a new version of the
/// connection's row, so the history stays.
/// </para>
/// </remarks>
public sealed class ConnectionDisabledStates : IConnectionDisabledStates, IConnectionTenants
{
    private const string PathName = "conn";
    private const string ContainerName = "ConnectionDisabled";
    private const string ConnectionContainerName = "Connection";

    /// <summary>
    /// Gets or sets how long a read of a connection's state may be given again to the same caller (FDW-3951). A deployment sets it before the
    /// host starts. A disable on another host is seen within this time, so it stays under five seconds.
    /// </summary>
    public static TimeSpan StateKeptFor { get; set; } = TimeSpan.FromSeconds(4);

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly string _dataStoreName;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly ICrossTenantChangePolicy _crossTenant;
    private readonly TimeProvider _time;
    private readonly ILogger<ConnectionDisabledStates> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionDisabledStates"/> class.</summary>
    /// <param name="gateways">The provider of the configuration gateways.</param>
    /// <param name="dataStoreName">The data store the connection tables live in.</param>
    /// <param name="accessor">The caller's authentication context, which an enable writes under as the tenant the state belongs to (FDW-4385).</param>
    /// <param name="crossTenant">The policy that decides whether an administrator of another tenant may enable the connection (FDW-4459).</param>
    /// <param name="time">The clock a state is stamped with.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionDisabledStates(
        IConfigurationGatewayProvider gateways, string dataStoreName, IAuthenticationContextAccessor accessor, ICrossTenantChangePolicy crossTenant, TimeProvider time, ILogger<ConnectionDisabledStates>? logger = null)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _accessor = accessor;
        _crossTenant = crossTenant;
        _time = time;
        _logger = logger ?? NullLogger<ConnectionDisabledStates>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ConnectionDisabledRecord?>> Read(Guid connectionId, CancellationToken cancellationToken = default)
    {
        var gateway = Gateway();
        if (!gateway.HasSucceeded(out var gatewayValue))
        {
            return gateway.PassUp<ConnectionDisabledRecord?>();
        }

        var current = await ReadCurrent(gatewayValue!, connectionId, useCache: true, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue))
        {
            return current.PassUp<ConnectionDisabledRecord?>();
        }

        return currentValue is { EnabledAt: null } disabled ? Result<ConnectionDisabledRecord?>.Succeeded(Record(disabled)) : Result<ConnectionDisabledRecord?>.NoValue();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, ConnectionDisabledRecord>>> ReadMany(
        IReadOnlyCollection<Guid> connectionIds, CancellationToken cancellationToken = default)
    {
        if (connectionIds.Count == 0)
        {
            return Result<IReadOnlyDictionary<Guid, ConnectionDisabledRecord>>.Succeeded(new Dictionary<Guid, ConnectionDisabledRecord>());
        }

        var gateway = Gateway();
        if (!gateway.HasSucceeded(out var gatewayValue))
        {
            return gateway.PassUp<IReadOnlyDictionary<Guid, ConnectionDisabledRecord>>();
        }

        var command = new QueryCommand<ConnectionDisabledConfiguration>
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = "ConnectionId", Operator = FilterOperators.ByName("In"), Value = connectionIds.Cast<object>().ToList() },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
                    ]
                }
            }
        };

        var rows = await gatewayValue!.Execute<IEnumerable<ConnectionDisabledConfiguration>>(command, Target(), useCache: false, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
        {
            return rows.Caused(ConnectionDisabledLog<ConnectionDisabledStates>.ReadManyFailed(_logger, connectionIds.Count, (rows.IsFailure ? rows.FailureReason().Message : rows.CurrentMessage ?? string.Empty))).WithoutValue().PassUp<IReadOnlyDictionary<Guid, ConnectionDisabledRecord>>();
        }

        // One current row per connection; a row with an EnabledAt is a connection enabled again.
        IReadOnlyDictionary<Guid, ConnectionDisabledRecord> disabled = rowsValue
            .Where(row => row.EnabledAt is null)
            .ToDictionary(row => row.ConnectionId, Record);
        return Result<IReadOnlyDictionary<Guid, ConnectionDisabledRecord>>.Succeeded(disabled);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ConnectionDisabledRecord>> Disable(
        Guid connectionId, Guid requestingTenantId, bool requesterMayDisableOtherTenants, string reason, string disabledBy, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Failure.From(ConnectionDisabledLog<ConnectionDisabledStates>.TextMissing(_logger, connectionId, "reason", "disable"));
        }

        if (string.IsNullOrWhiteSpace(disabledBy))
        {
            return Failure.From(ConnectionDisabledLog<ConnectionDisabledStates>.TextMissing(_logger, connectionId, "name of who disables it", "disable"));
        }

        var gateway = Gateway();
        if (!gateway.HasSucceeded(out var gatewayValue))
        {
            return gateway.PassUp<ConnectionDisabledRecord>();
        }

        // Why the owner is read and checked first (FDW-4192): the escalation service runs a consequence under the system identity, which the row-level security policy lets write any tenant's rows,
        // so the policy cannot refuse a tenant's rule that disables another tenant's connection. Only the connection's own tenant may disable it, unless the caller states that the requester may disable another's (a global-tenant rule the platform allows).
        var owner = await ReadOwner(gatewayValue!, connectionId, cancellationToken).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var ownerValue) || ownerValue is null)
        {
            return owner.PassUp<ConnectionDisabledRecord>();
        }

        if (ownerValue.TenantId != requestingTenantId && !requesterMayDisableOtherTenants)
        {
            return Failure.From(ConnectionDisabledLog<ConnectionDisabledStates>.OtherTenantsConnection(_logger, connectionId, ownerValue.TenantId, requestingTenantId));
        }

        var current = await ReadCurrent(gatewayValue!, connectionId, useCache: false, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue))
        {
            return current.PassUp<ConnectionDisabledRecord>();
        }

        if (currentValue is { EnabledAt: null } already)
        {
            ConnectionDisabledLog<ConnectionDisabledStates>.AlreadyDisabled(_logger, connectionId);
            return Result<ConnectionDisabledRecord>.Succeeded(Record(already));
        }

        var row = new ConnectionDisabledConfiguration
        {
            Id = currentValue is null ? Guid.CreateVersion7() : currentValue.Id,
            ConnectionId = connectionId,
            DisabledAt = _time.GetUtcNow(),
            DisabledReason = reason,
            DisabledBy = disabledBy,
            TenantId = ownerValue.TenantId,
            VisibilityGroupId = ownerValue.VisibilityGroupId,
            CreateDate = _time.GetUtcNow(),
        };

        var saved = await Save(gatewayValue!, row, currentValue is not null, cancellationToken).ConfigureAwait(false);
        if (!saved.HasSucceeded(out _))
        {
            // A write the row-level security policy refuses stays a forbidden failure, with its own code, so the caller can tell it from a fault (FDW-4193).
            return FailureCategory.IsForbidden(saved)
                ? saved.PassUp<ConnectionDisabledRecord>()
                : saved.Caused(ConnectionDisabledLog<ConnectionDisabledStates>.DisableNotSaved(_logger, connectionId, saved.IsFailure ? saved.FailureReason().Message : saved.CurrentMessage ?? string.Empty)).WithoutValue().PassUp<ConnectionDisabledRecord>();
        }

        ConnectionDisabledLog<ConnectionDisabledStates>.Disabled(_logger, connectionId, disabledBy, reason);
        return Result<ConnectionDisabledRecord>.Succeeded(Record(row));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Enable(Guid connectionId, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Failure.From(ConnectionDisabledLog<ConnectionDisabledStates>.TextMissing(_logger, connectionId, "reason", "enable"));
        }

        var gateway = Gateway();
        if (!gateway.HasSucceeded(out var gatewayValue))
        {
            return gateway.PassUp();
        }

        var current = await ReadCurrent(gatewayValue!, connectionId, useCache: false, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue))
        {
            return current.PassUp();
        }

        if (currentValue is not { EnabledAt: null } disabled)
        {
            ConnectionDisabledLog<ConnectionDisabledStates>.NotDisabled(_logger, connectionId);
            return Result.Succeeded();
        }

        var row = new ConnectionDisabledConfiguration
        {
            Id = disabled.Id,
            ConnectionId = connectionId,
            DisabledAt = disabled.DisabledAt,
            DisabledReason = disabled.DisabledReason,
            DisabledBy = disabled.DisabledBy,
            EnabledAt = _time.GetUtcNow(),
            EnabledReason = reason,
            TenantId = disabled.TenantId,
            VisibilityGroupId = disabled.VisibilityGroupId,
            CreateDate = _time.GetUtcNow(),
        };

        // Why written as the tenant the state belongs to (FDW-4385): the state row is the connection's own tenant's (the disabler stamps it), and an administrator of another tenant
        // who can read the connection may clear it; the row-level security policy refuses a write of another tenant's row by that administrator. The caller has been authorised
        // (the endpoint's policy, and its read of the connection, which returns only one the caller can see); the scope decides only whose row the write belongs to, as when a
        // platform administrator changes a role of another tenant. A state that names no tenant cannot be written as one, and is never given a stand-in.
        if (disabled.TenantId is not { } stateTenant)
        {
            return Failure.From(ConnectionDisabledLog<ConnectionDisabledStates>.StateTenantMissing(_logger, connectionId));
        }

        // Whether the caller's tenant may change another tenant's connection is configuration (FDW-4459): decided here, before the scope below changes whose tenant is in force.
        var permitted = await _crossTenant.Permit(CrossTenantChangeOption.ConnectionEnable, stateTenant, _accessor.Current?.ActiveTenantId, cancellationToken).ConfigureAwait(false);
        if (!permitted.IsSuccess)
        {
            return permitted;
        }

        var enabledBy = _accessor.Current?.UserId ?? LogPlaceholders.NullName;
        Result<ConfigurationWriteResult> saved;
        using (new SystemAuthenticationContextScope(_accessor, stateTenant))
        {
            saved = await Save(gatewayValue!, row, replacesCurrent: true, cancellationToken).ConfigureAwait(false);
        }

        if (!saved.HasSucceeded(out _))
        {
            // A write the row-level security policy refuses stays a forbidden failure, with our own code and sentence, so the caller can tell it from a fault and is never
            // told the database's text (FDW-4193, FDW-4459). Any other result of the save, a cancel included, passes up whole.
            return FailureCategory.IsForbidden(saved)
                ? Failure.From(ConnectionDisabledLog<ConnectionDisabledStates>.EnableRefusedBySecurityPolicy(_logger, connectionId))
                : saved.Caused(ConnectionDisabledLog<ConnectionDisabledStates>.EnableNotSaved(_logger, connectionId, saved.IsFailure ? saved.FailureReason().Message : saved.CurrentMessage ?? string.Empty)).WithoutValue();
        }

        ConnectionDisabledLog<ConnectionDisabledStates>.Enabled(_logger, connectionId, enabledBy, reason);
        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IConfigurationGateway> Gateway()
    {
        var gateway = _gateways.Get(_dataStoreName);
        return gateway.HasSucceeded(out _)
            ? gateway
            : gateway.Caused(ConnectionDisabledLog<ConnectionDisabledStates>.GatewayUnavailable(_logger, _dataStoreName, gateway.IsFailure ? gateway.FailureReason().Message : gateway.CurrentMessage ?? string.Empty)).WithoutValue().PassUp<IConfigurationGateway>();
    }

    private DataStoreTarget Target() => new(_dataStoreName, PathName, ContainerName);

    // The current row of a connection, or nothing when the connection never had one: kept for StateKeptFor whether it was read for a command
    // or read for itself by a change, so no read of the row is ever kept longer.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ConnectionDisabledConfiguration?>> ReadCurrent(
        IConfigurationGateway gateway, Guid connectionId, bool useCache, CancellationToken cancellationToken)
    {
        var command = new QueryCommand<ConnectionDisabledConfiguration>
        {
            Metadata = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { [CachePolicy.CacheDurationKey] = StateKeptFor },
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = "ConnectionId", Operator = FilterOperators.ByName("Equal"), Value = connectionId },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
                    ]
                }
            }
        };

        var rows = await gateway.Execute<IEnumerable<ConnectionDisabledConfiguration>>(command, Target(), useCache, cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is not null
            ? (rowsValue.FirstOrDefault()) is { } found ? Result<ConnectionDisabledConfiguration?>.Succeeded(found) : Result<ConnectionDisabledConfiguration?>.NoValue()
            : rows.Caused(ConnectionDisabledLog<ConnectionDisabledStates>.ReadFailed(_logger, connectionId, rows.IsFailure ? rows.FailureReason().Message : rows.CurrentMessage ?? string.Empty)).WithoutValue().PassUp<ConnectionDisabledConfiguration?>();
    }

    /// <inheritdoc/>
    /// <remarks>The same read of the connection's row a disable makes to stamp the state with the connection's own tenant (FDW-4192).</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> TenantOf(Guid connectionId, CancellationToken cancellationToken = default)
    {
        var gateway = Gateway();
        if (!gateway.HasSucceeded(out var gatewayValue))
        {
            return gateway.PassUp<Guid>();
        }

        var owner = await ReadOwner(gatewayValue!, connectionId, cancellationToken).ConfigureAwait(false);
        return !owner.HasSucceeded(out var ownerValue) || ownerValue is not { } connection
            ? owner.PassUp<Guid>()
            : Result<Guid>.Succeeded(connection.TenantId);
    }

    // The part of the connection's row that says whose it is (its tenant and visibility group): a connection that is not there to this reader is a failure and never a stand-in tenant.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ConnectionTenantConfiguration>> ReadOwner(IConfigurationGateway gateway, Guid connectionId, CancellationToken cancellationToken)
    {
        var command = new QueryCommand<ConnectionTenantConfiguration>
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = "Id", Operator = FilterOperators.ByName("Equal"), Value = connectionId },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
                    ]
                }
            }
        };

        var rows = await gateway.Execute<IEnumerable<ConnectionTenantConfiguration>>(
            command, new DataStoreTarget(_dataStoreName, PathName, ConnectionContainerName), useCache: false, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
        {
            return rows.Caused(ConnectionDisabledLog<ConnectionDisabledStates>.TenantNotRead(_logger, connectionId, (rows.IsFailure ? rows.FailureReason().Message : rows.CurrentMessage ?? string.Empty))).WithoutValue().PassUp<ConnectionTenantConfiguration>();
        }

        return rowsValue.FirstOrDefault() is { } connection
            ? Result<ConnectionTenantConfiguration>.Succeeded(connection)
            : Failure.From(ConnectionDisabledLog<ConnectionDisabledStates>.ConnectionNotFound(_logger, connectionId));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<ConfigurationWriteResult>> Save(
        IConfigurationGateway gateway, ConnectionDisabledConfiguration row, bool replacesCurrent, CancellationToken cancellationToken)
        => gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<ConnectionDisabledConfiguration>(row, replacesCurrent), Target(), cancellationToken);

    private static ConnectionDisabledRecord Record(ConnectionDisabledConfiguration row)
        => new(row.ConnectionId, row.DisabledAt, row.DisabledReason, row.DisabledBy);
}
