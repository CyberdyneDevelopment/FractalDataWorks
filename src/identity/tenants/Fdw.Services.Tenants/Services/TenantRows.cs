using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Services.Tenants.Logging;

namespace Fdw.Services.Tenants;

/// <summary>The reads <see cref="TenantProvider"/> and <see cref="ITenantAccess"/> share: the facts every tenant's access rule asks, what an implementation name means, and
/// the rows of the tenants' own tables (FDW-9988).</summary>
internal sealed class TenantRows
{
    // A read of every tenant: the count is the store's, and the page has to state one.
    private const int EveryRow = int.MaxValue - 1;

    private readonly ITenantConfigurationProvider _tenants;
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly Func<TenantTables> _tables;
    private readonly ILogger<TenantRows> _logger;

    /// <summary>Initializes a new instance of the <see cref="TenantRows"/> class.</summary>
    /// <param name="tenants">Supplies the configured tenants.</param>
    /// <param name="gateways">Supplies the gateway onto the store of the features, the roles and the memberships.</param>
    /// <param name="tables">Reads where those are stored, the first time one is asked for.</param>
    /// <param name="logger">The owner's logger.</param>
    internal TenantRows(ITenantConfigurationProvider tenants, IConfigurationGatewayProvider gateways, Func<TenantTables> tables, ILogger logger)
    {
        _tenants = tenants;
        _gateways = gateways;
        _tables = tables;
        _logger = logger.ForOwner<TenantRows>();
    }

    // What the access rule asks of every tenant, from the domain rows alone: no theme, connection or limit is read to say who may act where.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<IReadOnlyCollection<TenantFact>>> Facts(CancellationToken ct)
    {
        var page = await _tenants.Get(new DomainQuery(null, null, 0, EveryRow, false, null), ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } read)
            return page.PassUp<IReadOnlyCollection<TenantFact>>();

        var rows = await read.Items.ToListAsync(ct).ConfigureAwait(false);
        if (!read.Outcome.IsSuccess)
            return read.Outcome.PassUp<IReadOnlyCollection<TenantFact>>();

        List<TenantFact> facts = [];
        foreach (var row in rows)
        {
            var implementation = ImplementationOf(row.Id, row.Implementation ?? string.Empty);
            if (!implementation.HasSucceeded(out var implementationValue) || implementationValue is not { } known)
                return implementation.PassUp<IReadOnlyCollection<TenantFact>>();

            facts.Add(new TenantFact(row.Id, row.IsActive, known.IsGlobal));
        }

        return Result<IReadOnlyCollection<TenantFact>>.Succeeded(facts);
    }

    [ReturnsResultCodes(60004)]
    internal Result<ITenantType> ImplementationOf(Guid tenantId, string name)
        => TenantTypes.ByName(name) is { } found && !ReferenceEquals(found, TenantTypes.NotFound)
            ? Result<ITenantType>.Succeeded(found)
            : Failure.From(TenantLookupLog<TenantRows>.ImplementationUnknown(_logger, tenantId, name));

    // The rows a filter selects, or the one message that says why they could not be read.
    [ReturnsResultCodes(60001, 90002, 90003)]
    [ReturnsResultCodeRange(20000, 60000)]
    [ReturnsResultCodeRange(60002, 90001)]
    [ReturnsResultCodeRange(90004, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<IReadOnlyList<TRow>>> Read<TRow>(
        Func<TenantTables, string> container, Func<QueryCommandBuilder<TRow>, QueryCommandBuilder<TRow>> filter,
        Func<string, string, Fdw.Messages.IGenericMessage> readFailed, CancellationToken ct)
        where TRow : class
    {
        var tables = _tables();
        var found = _gateways.Get(tables.DataStoreName);
        // A cancel passes up whole, never as the failure below (FDW-6830).
        if (found.IsCancelled) return found.PassUp<IReadOnlyList<TRow>>();
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } gateway)
            return found.Caused(TenantLookupLog<TenantRows>.StoreUnavailable(_logger, found.CurrentMessage ?? string.Empty)).PassUp<IReadOnlyList<TRow>>();

        var name = container(tables);
        var read = await gateway.Execute<IEnumerable<TRow>>(
            filter(Query.From<TRow>(tables.DataStoreName, tables.PathName, name)).Build(), ct).ConfigureAwait(false);
        if (read.IsCancelled) return read.PassUp<IReadOnlyList<TRow>>();

        return read.HasSucceeded(out var readValue) && readValue is { } rows
            ? Result<IReadOnlyList<TRow>>.Succeeded([.. rows])
            : read.Caused(readFailed(name, read.CurrentMessage ?? string.Empty)).PassUp<IReadOnlyList<TRow>>();
    }
}
