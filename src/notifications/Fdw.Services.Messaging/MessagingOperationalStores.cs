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
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Messaging;

/// <summary>The data store of the messages, alerts and access requests (FDW-10819).</summary>
/// <remarks>
/// The rows the platform's tenants own count; where there is none, every row counts. A schema that does not declare <c>msg.MessagingConfiguration</c>
/// keeps no messages.
/// </remarks>
public sealed class MessagingOperationalStores : IOperationalStores
{
    private const string MessagingPath = "msg";
    private const string MessagingContainer = "MessagingConfiguration";

    /// <summary>Gets or sets how long a read of the messaging rows may be given again. A deployment sets it before the host starts.</summary>
    public static TimeSpan RowsKeptFor { get; set; } = TimeSpan.FromSeconds(4);

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly string _dataStoreName;

    /// <summary>Initializes a new instance of the <see cref="MessagingOperationalStores"/> class.</summary>
    /// <param name="gateways">The provider of the configuration gateways.</param>
    /// <param name="dataStoreName">The data store the messaging tables live in.</param>
    public MessagingOperationalStores(IConfigurationGatewayProvider gateways, string dataStoreName)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<string>>> Names(CancellationToken cancellationToken = default)
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (!gateway.HasSucceeded(out var store) || store is null)
        {
            return gateway.PassUp<IReadOnlyList<string>>();
        }

        if (!store.DataStores
            .Where(declared => string.Equals(declared.Name, _dataStoreName, StringComparison.Ordinal))
            .SelectMany(declared => declared.Paths)
            .Any(path => string.Equals(path.Name, MessagingPath, StringComparison.Ordinal)
                && path.Containers.Any(container => string.Equals(container.Name, MessagingContainer, StringComparison.Ordinal))))
        {
            return Result<IReadOnlyList<string>>.Succeeded([]);
        }

        var command = new QueryCommand<MessagingStoreConfiguration>
        {
            Metadata = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { [CachePolicy.CacheDurationKey] = RowsKeptFor },
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = nameof(MessagingStoreConfiguration.IsCurrent), Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = nameof(MessagingStoreConfiguration.IsDeleted), Operator = FilterOperators.ByName("Equal"), Value = false },
                    ]
                }
            }
        };

        var read = await store.Execute<IEnumerable<MessagingStoreConfiguration>>(
            command, new DataStoreTarget(_dataStoreName, MessagingPath, MessagingContainer), useCache: true, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var found) || found is null)
        {
            return read.PassUp<IReadOnlyList<string>>();
        }

        var rows = found.Where(row => !string.IsNullOrWhiteSpace(row.DataStoreName)).ToList();
        var platform = rows.Where(row => PlatformTenants.Owns(row.TenantId)).ToList();
        return Result<IReadOnlyList<string>>.Succeeded(
            [.. (platform.Count > 0 ? platform : rows).Select(row => row.DataStoreName).Distinct(StringComparer.OrdinalIgnoreCase)]);
    }
}
