using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Caching;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Purposes;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Connections.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>Refuses a connection a grant or the host's file gives a purpose (FDW-10801).</summary>
/// <remarks>
/// <para>
/// The grants are read in the system context, because <c>tenant.ConnectionGrantConfiguration</c> shows a tenant only its own: a connection granted to one
/// tenant is refused to every other as well. The answer says that the connection serves a purpose and never whom it is granted to.
/// </para>
/// <para>
/// A read is kept in the configuration gateway's cache for <see cref="GrantsKeptFor"/>. A read that failed is never kept, and it refuses the connection. A rename reads anew.
/// </para>
/// </remarks>
public sealed class ConnectionPurposeGate : IConnectionPurposeGate
{
    private const string GrantPath = "tenant";
    private const string GrantContainer = "ConnectionGrantConfiguration";
    private const string ConnectionPath = "conn";
    private const string ConnectionContainer = "Connection";

    /// <summary>
    /// Gets or sets how long a read of a connection's grants may be given again. A deployment sets it before the host starts. A grant made on another host is
    /// seen within this time.
    /// </summary>
    public static TimeSpan GrantsKeptFor { get; set; } = TimeSpan.FromSeconds(4);

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly string _dataStoreName;
    private readonly IDeclaredDocumentRecordConnectionProvider _declared;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly ILogger<ConnectionPurposeGate> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionPurposeGate"/> class.</summary>
    /// <param name="gateways">The provider of the configuration gateways.</param>
    /// <param name="dataStoreName">The data store the connection and grant tables live in.</param>
    /// <param name="declared">The purposes the host's file gives its connections.</param>
    /// <param name="accessor">The caller's authentication context, set to the system's for the read alone.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionPurposeGate(
        IConfigurationGatewayProvider gateways,
        string dataStoreName,
        IDeclaredDocumentRecordConnectionProvider declared,
        IAuthenticationContextAccessor accessor,
        ILogger<ConnectionPurposeGate>? logger = null)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _declared = declared;
        _accessor = accessor;
        _logger = logger ?? NullLogger<ConnectionPurposeGate>.Instance;
    }

    /// <inheritdoc/>
    /// <remarks>A schema that does not declare <c>conn.Connection</c> has no stored connection to refuse, so nothing is asked of it.</remarks>
    public IGenericResult Declared()
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } store)
        {
            return gateway;
        }

        var paths = store.DataStores
            .Where(declared => string.Equals(declared.Name, _dataStoreName, StringComparison.Ordinal))
            .SelectMany(declared => declared.Paths)
            .ToList();
        return !Holds(paths, ConnectionPath, ConnectionContainer) || Holds(paths, GrantPath, GrantContainer)
            ? GenericResult.Success()
            : GenericResult.Failure(ConnectionPurposeLog.GrantsNotDeclared(_logger, _dataStoreName));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Admit(string connectionName, CancellationToken cancellationToken = default)
    {
        var purpose = await Purpose(connectionName, useCache: true, cancellationToken).ConfigureAwait(false);
        return purpose.IsFailure || string.IsNullOrEmpty(purpose.Value)
            ? purpose
            : GenericResult.Failure(
                ConnectionsResultCodes.ByName("ConnectionServesPurpose"),
                _logger,
                ResultDetails.Create("name", connectionName, "purpose", purpose.Value));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> AdmitRename(string connectionName, string newName, CancellationToken cancellationToken = default)
    {
        var purpose = await Purpose(connectionName, useCache: false, cancellationToken).ConfigureAwait(false);
        return purpose.IsFailure || string.IsNullOrEmpty(purpose.Value)
            ? purpose
            : GenericResult.Failure(
                ConnectionsResultCodes.ByName("ConnectionKeepsItsName"),
                _logger,
                ResultDetails.Create("name", connectionName, "purpose", purpose.Value, "newName", newName));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Admit(Guid connectionId, CancellationToken cancellationToken = default)
    {
        var rows = await Current<ConnectionNameConfiguration>(
            ConnectionPath, ConnectionContainer, nameof(ConnectionNameConfiguration.Id), connectionId, useCache: true, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure || rows.Value is not { } found)
        {
            return rows;
        }

        return found.Count == 0
            ? GenericResult.Success()
            : await Admit(found[0].Name, cancellationToken).ConfigureAwait(false);
    }

    private static bool Holds(IReadOnlyList<IDataNodePath> paths, string path, string container)
        => paths.Any(declared => string.Equals(declared.Name, path, StringComparison.Ordinal)
            && declared.Containers.Any(held => string.Equals(held.Name, container, StringComparison.Ordinal)));

    // The purposes a connection serves, or the empty text when it serves none.
    private async Task<IGenericResult<string>> Purpose(string connectionName, bool useCache, CancellationToken cancellationToken)
    {
        if (_declared.ServesDocumentRecords(connectionName))
        {
            return GenericResult<string>.Success(ConnectionPurposes.ByName("DocumentRecords").Name);
        }

        var grants = await Current<ConnectionGrantPurposeConfiguration>(
            GrantPath, GrantContainer, nameof(ConnectionGrantPurposeConfiguration.ConnectionName), connectionName, useCache, cancellationToken).ConfigureAwait(false);
        return grants.IsFailure || grants.Value is not { } granted
            ? grants.ToNewResult<string>()
            : GenericResult<string>.Success(string.Join(", ", granted.Select(grant => grant.Purpose).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)));
    }

    // The current rows of a container whose field equals the value, read as the system.
    private async Task<IGenericResult<IReadOnlyList<TRow>>> Current<TRow>(
        string path, string container, string field, object value, bool useCache, CancellationToken cancellationToken)
        where TRow : class
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } store)
        {
            return GenericResult<IReadOnlyList<TRow>>.Failure(ConnectionPurposeLog.ReadFailed(_logger, $"{value}", gateway.NoValueReason().Message));
        }

        var command = new QueryCommand<TRow>
        {
            Metadata = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { [CachePolicy.CacheDurationKey] = GrantsKeptFor },
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = field, Operator = FilterOperators.ByName("Equal"), Value = value },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
                    ]
                }
            }
        };

        using var system = new SystemAuthenticationContextScope(_accessor);
        var rows = await store.Execute<IEnumerable<TRow>>(command, new DataStoreTarget(_dataStoreName, path, container), useCache, cancellationToken).ConfigureAwait(false);
        return rows.IsSuccess && rows.Value is { } read
            ? GenericResult<IReadOnlyList<TRow>>.Success([.. read])
            : GenericResult<IReadOnlyList<TRow>>.Failure(ConnectionPurposeLog.ReadFailed(_logger, $"{value}", rows.NoValueReason().Message));
    }
}
