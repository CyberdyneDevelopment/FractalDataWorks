using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Configuration;
using Fdw.Services.Multitenancy.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Multitenancy;

/// <summary>The reads <see cref="TenantProvider"/> and <see cref="TenantAccess"/> share: the facts every tenant's access rule asks, what an implementation name means, and
/// the rows of the tenants' own tables (FDW-9988).</summary>
internal sealed class TenantRows
{
    // A read of every tenant: the count is the store's, and the page has to state one.
    private const int EveryRow = int.MaxValue - 1;

    private readonly ITenantConfigurationProvider _tenants;
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly Func<TenantTables> _tables;
    private readonly ILogger _logger;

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
        _logger = logger;
    }

    // What the access rule asks of every tenant, from the domain rows alone: no theme, connection or limit is read to say who may act where.
    internal async Task<IGenericResult<IReadOnlyCollection<TenantFact>>> Facts(CancellationToken ct)
    {
        var page = await _tenants.Get(new DomainQuery(null, null, 0, EveryRow, false, null), ct).ConfigureAwait(false);
        if (!page.IsSuccess || page.Value is not { } read)
            return page.ToNewResult<IReadOnlyCollection<TenantFact>>();

        var rows = await read.Items.ToListAsync(ct).ConfigureAwait(false);
        if (read.Outcome.IsFailure)
            return read.Outcome.ToNewResult<IReadOnlyCollection<TenantFact>>();

        List<TenantFact> facts = [];
        foreach (var row in rows)
        {
            var implementation = ImplementationOf(row.Id, row.Implementation ?? string.Empty);
            if (implementation.IsFailure || implementation.Value is not { } known)
                return implementation.ToNewResult<IReadOnlyCollection<TenantFact>>();

            facts.Add(new TenantFact(row.Id, row.IsActive, known.IsGlobal));
        }

        return GenericResult<IReadOnlyCollection<TenantFact>>.Success(facts);
    }

    internal IGenericResult<ITenantImplementation> ImplementationOf(Guid tenantId, string name)
        => TenantImplementations.ByName(name) is { } found && !ReferenceEquals(found, TenantImplementations.NotFound)
            ? GenericResult<ITenantImplementation>.Success(found)
            : GenericResult<ITenantImplementation>.Failure(TenantLookupLog.ImplementationUnknown(_logger, tenantId, name));

    // The rows a filter selects, or the one message that says why they could not be read.
    internal async Task<IGenericResult<IReadOnlyList<TRow>>> Read<TRow>(
        Func<TenantTables, string> container, Func<QueryCommandBuilder<TRow>, QueryCommandBuilder<TRow>> filter,
        Func<string, string, Fdw.Messages.IGenericMessage> readFailed, CancellationToken ct)
        where TRow : class
    {
        var tables = _tables();
        var found = _gateways.Get(tables.DataStoreName);
        if (found.IsFailure || found.Value is not { } gateway)
            return GenericResult<IReadOnlyList<TRow>>.Failure(TenantLookupLog.StoreUnavailable(_logger, found.CurrentMessage ?? string.Empty));

        var name = container(tables);
        var read = await gateway.Execute<IEnumerable<TRow>>(
            filter(Query.From<TRow>(tables.DataStoreName, tables.PathName, name)).Build(), ct).ConfigureAwait(false);
        return read.IsSuccess && read.Value is { } rows
            ? GenericResult<IReadOnlyList<TRow>>.Success([.. rows])
            : GenericResult<IReadOnlyList<TRow>>.Failure(readFailed(name, read.CurrentMessage ?? string.Empty));
    }
}
