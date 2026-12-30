using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Multitenancy;

/// <summary>
/// What the retention policies and the legal holds share: the gateway of the tenant tables and the read of an organization's rows (FDW-1575).
/// </summary>
internal sealed class RetentionStore
{
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly ILogger<RetentionStore> _logger;

    internal RetentionStore(IConfigurationGatewayProvider gateways, RetentionTables tables, ILogger<RetentionStore> logger)
    {
        _gateways = gateways;
        Tables = tables;
        _logger = logger;
    }

    internal RetentionTables Tables { get; }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal Result<IConfigurationGateway> Gateway() => _gateways.Get(Tables.DataStoreName);

    // The rows of one organization in a table, or the failure to read them, named by what they are.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<IReadOnlyList<TRow>>> Rows<TRow>(
        string table, Guid tenantId, Guid organizationId, string what, CancellationToken cancellationToken)
    {
        var gateway = Gateway();
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (gateway.IsCancelled)
            return gateway.PassUp<IReadOnlyList<TRow>>();

        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } resolved)
        {
            return gateway.Caused(RetentionLog<RetentionStore>.ReadFailed(_logger, what, gateway.CurrentMessage)).PassUp<IReadOnlyList<TRow>>();
        }

        var read = await resolved.Execute<IEnumerable<TRow>>(
            Query.From<TRow>(Tables.DataStoreName, Tables.PathName, table).Where("TenantId", tenantId).Where("OrganizationId", organizationId).Build(),
            cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (read.IsCancelled)
            return read.PassUp<IReadOnlyList<TRow>>();

        return read.HasSucceeded(out var readValue) && readValue is { } rows
            ? Result<IReadOnlyList<TRow>>.Succeeded([.. rows])
            : read.Caused(RetentionLog<RetentionStore>.ReadFailed(_logger, what, read.CurrentMessage)).PassUp<IReadOnlyList<TRow>>();
    }
}
