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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Tenants.Configuration;
using Fdw.Services.Tenants.Logging;

namespace Fdw.Services.Tenants;

/// <summary>Answers what a tenant is, from the configured tenants (FDW-9987). Every host runs this one provider; who may act in a tenant is <see cref="ITenantAccess"/> (FDW-9988).</summary>
/// <remarks>
/// The tenants come from <see cref="ITenantConfigurationProvider"/>. Whether a tenant is the home tenant, and whether a user may switch into it, is what its
/// implementation means (<see cref="TenantTypes"/>); an implementation this host does not have fails the read, because a guess would decide who may act
/// in every tenant.
/// </remarks>
public sealed class TenantProvider : ITenantProvider
{
    private readonly ITenantConfigurationProvider _tenants;
    private readonly TenantRows _rows;
    private readonly ILogger<TenantProvider> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ITenant>> Get(Guid tenantId, CancellationToken ct = default)
    {
        var found = await _tenants.Get(tenantId, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<ITenant>();

        return foundValue is { } record
            ? await Whole(record, ct).ConfigureAwait(false)
            : Failure.From(TenantLookupLog<TenantProvider>.TenantNotFound(_logger, tenantId));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ITenant>> Get(string nameOrSlug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nameOrSlug))
            return Failure.From(TenantLookupLog<TenantProvider>.TenantNameOrSlugNotFound(_logger, string.Empty));

        var found = await _tenants.Get(nameOrSlug, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<ITenant>();

        return foundValue is { } record
            ? await Whole(record, ct).ConfigureAwait(false)
            : Failure.From(TenantLookupLog<TenantProvider>.TenantNameOrSlugNotFound(_logger, nameOrSlug));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IEnumerable<ITenant>>> Get(CancellationToken ct = default)
    {
        var records = await _tenants.Get(ct).ConfigureAwait(false);
        return records.HasSucceeded(out var recordsValue) && recordsValue is { } read
            ? await Whole(read, null, ct).ConfigureAwait(false)
            : records.PassUp<IEnumerable<ITenant>>();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IEnumerable<ITenant>>> GetDeleted(CancellationToken ct = default)
    {
        var records = await _tenants.GetDeleted(ct).ConfigureAwait(false);
        return records.HasSucceeded(out var recordsValue) && recordsValue is { } read
            ? await Whole(read, null, ct).ConfigureAwait(false)
            : records.PassUp<IEnumerable<ITenant>>();
    }

    [ReturnsResultCodes(60001, 60004, 90002, 90003, 91010)]
    [ReturnsResultCodeRange(20000, 60000)]
    [ReturnsResultCodeRange(60002, 60003)]
    [ReturnsResultCodeRange(60005, 90001)]
    [ReturnsResultCodeRange(90004, 91009)]
    [ReturnsResultCodeRange(91011, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ITenant>> Whole(ITenantImplementationConfiguration record, CancellationToken ct)
    {
        var whole = await Whole([record], record.Id, ct).ConfigureAwait(false);
        return whole.HasSucceeded(out var wholeValue) && wholeValue is { } tenants
            ? Result<ITenant>.Succeeded(tenants.Single())
            : whole.PassUp<ITenant>();
    }

    // The records with their features and roles. Those are two reads however many tenants there are: one tenant's rows, or every tenant's when none is stated.
    [ReturnsResultCodes(60001, 60004, 90002, 90003, 91010)]
    [ReturnsResultCodeRange(20000, 60000)]
    [ReturnsResultCodeRange(60002, 60003)]
    [ReturnsResultCodeRange(60005, 90001)]
    [ReturnsResultCodeRange(90004, 91009)]
    [ReturnsResultCodeRange(91011, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IEnumerable<ITenant>>> Whole(IReadOnlyList<ITenantImplementationConfiguration> records, Guid? only, CancellationToken ct)
    {
        var features = await _rows.Read<TenantFeatureRow>(
            tables => tables.Features,
            query => only is { } tenant ? query.Where("TenantId", tenant) : query,
            (container, reason) => TenantLookupLog<TenantProvider>.TenantDetailReadFailed(_logger, container, reason),
            ct).ConfigureAwait(false);
        if (!features.HasSucceeded(out var featuresValue) || featuresValue is not { } switchedOn)
            return features.PassUp<IEnumerable<ITenant>>();

        var roles = await _rows.Read<TenantRoleRow>(
            tables => tables.Roles,
            query => only is { } tenant ? query.Where("TenantId", tenant) : query,
            (container, reason) => TenantLookupLog<TenantProvider>.TenantDetailReadFailed(_logger, container, reason),
            ct).ConfigureAwait(false);
        if (!roles.HasSucceeded(out var rolesValue) || rolesValue is not { } offered)
            return roles.PassUp<IEnumerable<ITenant>>();

        var featuresOf = switchedOn.ToLookup(row => row.TenantId, row => row.Feature);
        var rolesOf = offered.ToLookup(row => row.TenantId, row => row.Role);
        List<ITenant> tenants = [];
        foreach (var record in records)
        {
            var implementation = _rows.ImplementationOf(record.Id, record.Implementation);
            if (!implementation.HasSucceeded(out var implementationValue) || implementationValue is not { } known)
                return implementation.PassUp<IEnumerable<ITenant>>();

            tenants.Add(new StoredTenant(record, known, featuresOf[record.Id], [.. rolesOf[record.Id]]));
        }

        return Result<IEnumerable<ITenant>>.Succeeded(tenants);
    }
}
