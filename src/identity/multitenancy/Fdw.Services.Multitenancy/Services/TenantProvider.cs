using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Configuration;
using Fdw.Services.Multitenancy.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Multitenancy;

/// <summary>Answers what a tenant is, from the configured tenants (FDW-9987). Every host runs this one provider; who may act in a tenant is <see cref="TenantAccess"/> (FDW-9988).</summary>
/// <remarks>
/// The tenants come from <see cref="ITenantConfigurationProvider"/>. Whether a tenant is the home tenant, and whether a user may switch into it, is what its
/// implementation means (<see cref="TenantImplementations"/>); an implementation this host does not have fails the read, because a guess would decide who may act
/// in every tenant.
/// </remarks>
public sealed class TenantProvider : ITenantProvider
{
    private readonly ITenantConfigurationProvider _tenants;
    private readonly TenantRows _rows;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="TenantProvider"/> class.</summary>
    /// <param name="tenants">Supplies the configured tenants.</param>
    /// <param name="gateways">Supplies the gateway onto the store of the features and the roles.</param>
    /// <param name="tables">Reads where those are stored, the first time one is asked for.</param>
    /// <param name="logger">Logger for this provider.</param>
    public TenantProvider(ITenantConfigurationProvider tenants, IConfigurationGatewayProvider gateways, Func<TenantTables> tables, ILogger<TenantProvider>? logger = null)
    {
        _tenants = tenants;
        _logger = logger ?? NullLogger<TenantProvider>.Instance;
        _rows = new TenantRows(tenants, gateways, tables, _logger);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<ITenant>> Get(Guid tenantId, CancellationToken ct = default)
    {
        var found = await _tenants.Get(tenantId, ct).ConfigureAwait(false);
        if (found.IsFailure)
            return found.ToNewResult<ITenant>();

        return found.Value is { } record
            ? await Whole(record, ct).ConfigureAwait(false)
            : GenericResult<ITenant>.Failure(TenantLookupLog.TenantNotFound(_logger, tenantId));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<ITenant>> Get(string nameOrSlug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nameOrSlug))
            return GenericResult<ITenant>.Failure(TenantLookupLog.TenantNameOrSlugNotFound(_logger, string.Empty));

        var found = await _tenants.Get(nameOrSlug, ct).ConfigureAwait(false);
        if (found.IsFailure)
            return found.ToNewResult<ITenant>();

        return found.Value is { } record
            ? await Whole(record, ct).ConfigureAwait(false)
            : GenericResult<ITenant>.Failure(TenantLookupLog.TenantNameOrSlugNotFound(_logger, nameOrSlug));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IEnumerable<ITenant>>> Get(CancellationToken ct = default)
    {
        var records = await _tenants.Get(ct).ConfigureAwait(false);
        return records.IsSuccess && records.Value is { } read
            ? await Whole(read, null, ct).ConfigureAwait(false)
            : records.ToNewResult<IEnumerable<ITenant>>();
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IEnumerable<ITenant>>> GetDeleted(CancellationToken ct = default)
    {
        var records = await _tenants.GetDeleted(ct).ConfigureAwait(false);
        return records.IsSuccess && records.Value is { } read
            ? await Whole(read, null, ct).ConfigureAwait(false)
            : records.ToNewResult<IEnumerable<ITenant>>();
    }

    private async Task<IGenericResult<ITenant>> Whole(ITenantImplementationConfiguration record, CancellationToken ct)
    {
        var whole = await Whole([record], record.Id, ct).ConfigureAwait(false);
        return whole.IsSuccess && whole.Value is { } tenants
            ? GenericResult<ITenant>.Success(tenants.Single())
            : whole.ToNewResult<ITenant>();
    }

    // The records with their features and roles. Those are two reads however many tenants there are: one tenant's rows, or every tenant's when none is stated.
    private async Task<IGenericResult<IEnumerable<ITenant>>> Whole(IReadOnlyList<ITenantImplementationConfiguration> records, Guid? only, CancellationToken ct)
    {
        var features = await _rows.Read<TenantFeatureRow>(
            tables => tables.Features,
            query => only is { } tenant ? query.Where("TenantId", tenant) : query,
            (container, reason) => TenantLookupLog.TenantDetailReadFailed(_logger, container, reason),
            ct).ConfigureAwait(false);
        if (features.IsFailure || features.Value is not { } switchedOn)
            return features.ToNewResult<IEnumerable<ITenant>>();

        var roles = await _rows.Read<TenantRoleRow>(
            tables => tables.Roles,
            query => only is { } tenant ? query.Where("TenantId", tenant) : query,
            (container, reason) => TenantLookupLog.TenantDetailReadFailed(_logger, container, reason),
            ct).ConfigureAwait(false);
        if (roles.IsFailure || roles.Value is not { } offered)
            return roles.ToNewResult<IEnumerable<ITenant>>();

        var featuresOf = switchedOn.ToLookup(row => row.TenantId, row => row.Feature);
        var rolesOf = offered.ToLookup(row => row.TenantId, row => row.Role);
        List<ITenant> tenants = [];
        foreach (var record in records)
        {
            var implementation = _rows.ImplementationOf(record.Id, record.Implementation);
            if (implementation.IsFailure || implementation.Value is not { } known)
                return implementation.ToNewResult<IEnumerable<ITenant>>();

            tenants.Add(new StoredTenant(record, known, featuresOf[record.Id], [.. rolesOf[record.Id]]));
        }

        return GenericResult<IEnumerable<ITenant>>.Success(tenants);
    }
}
