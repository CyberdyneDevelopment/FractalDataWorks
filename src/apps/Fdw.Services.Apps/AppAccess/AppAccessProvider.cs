using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Logging;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Apps;

/// <summary>Reads and changes which apps a tenant and an organization have, over the tables <see cref="AppAccessTables"/> states (FDW-9996, FDW-9997).</summary>
/// <remarks>
/// A tenant has an app while it has a row for it. An organization has an app while its tenant has it and there is no row that takes it away, so an app a tenant gets later
/// reaches its organizations too, and an organization that took its last app away has none. Rows hold an app's id, which is never used again, so the rows of a deleted app
/// have no effect: only apps that are there are listed.
/// </remarks>
public sealed class AppAccessProvider : IAppAccessProvider
{
    private readonly IAppConfigurationProvider _apps;
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly AppAccessTables _tables;
    private readonly IScopeAuthority _authority;
    private readonly IOrganizationScope _organizations;
    private readonly IAuthenticationContextAccessor _caller;
    private readonly ILogger<AppAccessProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="AppAccessProvider"/> class.</summary>
    /// <param name="apps">Reads the apps there are.</param>
    /// <param name="gateways">Supplies the configuration gateway of the tables.</param>
    /// <param name="tables">Where the lists are kept.</param>
    /// <param name="authority">Says whether the caller holds a right for a whole company.</param>
    /// <param name="organizations">Says whether the caller holds a right for an organization, and which tenant it is in.</param>
    /// <param name="caller">Supplies the signed-in person, with the tenant and the organization they act in.</param>
    /// <param name="logger">The logger.</param>
    public AppAccessProvider(
        IAppConfigurationProvider apps, IConfigurationGatewayProvider gateways, AppAccessTables tables, IScopeAuthority authority, IOrganizationScope organizations,
        IAuthenticationContextAccessor caller, ILogger<AppAccessProvider>? logger)
    {
        _apps = apps;
        _gateways = gateways;
        _tables = tables;
        _authority = authority;
        _organizations = organizations;
        _caller = caller;
        _logger = logger ?? NullLogger<AppAccessProvider>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<AppState>>> ForTenant(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var may = await _authority.May(AppAccessRights.TenantRead, new ThingScope(tenantId, null), cancellationToken).ConfigureAwait(false);
        if (may.IsFailure)
            return may.ToNewResult<IReadOnlyList<AppState>>();

        var held = await HeldBy(tenantId, cancellationToken).ConfigureAwait(false);
        return held.IsFailure
            ? held.ToNewResult<IReadOnlyList<AppState>>()
            : await States(_ => true, held.Value!.Contains, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<AppState>> SetForTenant(Guid tenantId, string app, bool enabled, CancellationToken cancellationToken = default)
    {
        var may = await _authority.May(AppAccessRights.TenantWrite, new ThingScope(tenantId, null), cancellationToken).ConfigureAwait(false);
        if (may.IsFailure)
            return may.ToNewResult<AppState>();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
            return found.ToNewResult<AppState>();

        var held = await HeldBy(tenantId, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure)
            return held.ToNewResult<AppState>();

        if (held.Value!.Contains(found.Value!.Id) != enabled)
        {
            var written = await _gateways.Execute<int>(
                _tables.DataStoreName,
                enabled
                    ? Insert.Into<TenantAppRow>(_tables.TenantTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                        .Value(new TenantAppRow { Id = Guid.CreateVersion7(), TenantId = tenantId, AppId = found.Value.Id })
                    : Delete.From(_tables.TenantTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                        .Where("TenantId", tenantId).Where("AppId", found.Value.Id).Build(),
                cancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
                return written.ToNewResult<AppState>();

            if (enabled)
                AppAccessLog.TenantGivenApp(_logger, found.Value.Name, tenantId);
            else
                AppAccessLog.TenantLostApp(_logger, found.Value.Name, tenantId);
        }

        return GenericResult<AppState>.Success(StateOf(found.Value, enabled));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<AppState>>> ForOrganization(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var tenant = await _organizations.TenantOf(OrganizationRights.Read, organizationId, cancellationToken).ConfigureAwait(false);
        if (tenant.IsFailure)
            return tenant.ToNewResult<IReadOnlyList<AppState>>();

        var held = await HeldBy(tenant.Value, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure)
            return held.ToNewResult<IReadOnlyList<AppState>>();

        var removed = await RemovedBy(tenant.Value, organizationId, cancellationToken).ConfigureAwait(false);
        return removed.IsFailure
            ? removed.ToNewResult<IReadOnlyList<AppState>>()
            : await States(held.Value!.Contains, app => !removed.Value!.Contains(app), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<AppState>> SetForOrganization(Guid organizationId, string app, bool enabled, CancellationToken cancellationToken = default)
    {
        var tenant = await _organizations.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (tenant.IsFailure)
            return tenant.ToNewResult<AppState>();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
            return found.ToNewResult<AppState>();

        var held = await HeldBy(tenant.Value, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure)
            return held.ToNewResult<AppState>();

        if (!held.Value!.Contains(found.Value!.Id))
            return GenericResult<AppState>.Failure(AppAccessLog.TenantLacksApp(_logger, found.Value.Name, organizationId, tenant.Value));

        var removed = await RemovedBy(tenant.Value, organizationId, cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
            return removed.ToNewResult<AppState>();

        if (removed.Value!.Contains(found.Value.Id) == enabled)
        {
            var written = await _gateways.Execute<int>(
                _tables.DataStoreName,
                enabled
                    ? Delete.From(_tables.RemovalTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                        .Where("OrganizationId", organizationId).Where("AppId", found.Value.Id).Build()
                    : Insert.Into<OrganizationAppRemovalRow>(_tables.RemovalTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                        .Value(new OrganizationAppRemovalRow { Id = Guid.CreateVersion7(), TenantId = tenant.Value, OrganizationId = organizationId, AppId = found.Value.Id }),
                cancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
                return written.ToNewResult<AppState>();

            if (enabled)
                AppAccessLog.OrganizationGivenApp(_logger, found.Value.Name, organizationId);
            else
                AppAccessLog.OrganizationLostApp(_logger, found.Value.Name, organizationId);
        }

        return GenericResult<AppState>.Success(StateOf(found.Value, enabled));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<IAppImplementationConfiguration>>> ForCaller(CancellationToken cancellationToken = default)
    {
        if (_caller.Current is not { IsAuthenticated: true, ActiveTenantId: { } tenantId } caller)
            return GenericResult<IReadOnlyList<IAppImplementationConfiguration>>.Failure(AppAccessLog.CallerRequired(_logger));

        var held = await HeldBy(tenantId, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure)
            return held.ToNewResult<IReadOnlyList<IAppImplementationConfiguration>>();

        if (caller.ActiveOrgId is not { } organizationId)
            return await Listed(held.Value!.Contains, cancellationToken).ConfigureAwait(false);

        var removed = await RemovedBy(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        return removed.IsFailure
            ? removed.ToNewResult<IReadOnlyList<IAppImplementationConfiguration>>()
            : await Listed(app => held.Value!.Contains(app) && !removed.Value!.Contains(app), cancellationToken).ConfigureAwait(false);
    }

    private static AppState StateOf(IAppImplementationConfiguration app, bool enabled) => new(app.Id, app.Name, app.Slug, app.DisplayName, enabled);

    // The apps that are listed, in name order, each on or off.
    private async Task<IGenericResult<IReadOnlyList<AppState>>> States(Func<Guid, bool> listed, Func<Guid, bool> enabled, CancellationToken cancellationToken)
    {
        var apps = await Listed(listed, cancellationToken).ConfigureAwait(false);
        return apps.IsFailure
            ? apps.ToNewResult<IReadOnlyList<AppState>>()
            : GenericResult<IReadOnlyList<AppState>>.Success([.. apps.Value!.Select(app => StateOf(app, enabled(app.Id)))]);
    }

    // The apps that are listed, in name order.
    private async Task<IGenericResult<IReadOnlyList<IAppImplementationConfiguration>>> Listed(Func<Guid, bool> listed, CancellationToken cancellationToken)
    {
        var apps = await _apps.Get(cancellationToken).ConfigureAwait(false);
        return apps.IsFailure
            ? apps.ToNewResult<IReadOnlyList<IAppImplementationConfiguration>>()
            : GenericResult<IReadOnlyList<IAppImplementationConfiguration>>.Success(
                [.. apps.Value!.Where(app => listed(app.Id)).OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase)]);
    }

    private async Task<IGenericResult<IAppImplementationConfiguration>> Find(string app, CancellationToken cancellationToken)
        => (await _apps.Get(app, cancellationToken).ConfigureAwait(false))
            .WhenAbsent(() => GenericResult<IAppImplementationConfiguration>.Failure(AppAccessLog.AppNotFound(_logger, app)));

    // The ids of the apps a tenant has.
    private async Task<IGenericResult<HashSet<Guid>>> HeldBy(Guid tenantId, CancellationToken cancellationToken)
    {
        var read = await _gateways.Execute<IEnumerable<TenantAppRow>>(
            _tables.DataStoreName,
            Query.From<TenantAppRow>(_tables.DataStoreName, _tables.PathName, _tables.TenantTable)
                .Where("TenantId", tenantId).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            cancellationToken).ConfigureAwait(false);
        return read.IsFailure
            ? read.ToNewResult<HashSet<Guid>>()
            : GenericResult<HashSet<Guid>>.Success([.. read.Value!.Select(row => row.AppId)]);
    }

    // The ids of the apps an organization took away.
    private async Task<IGenericResult<HashSet<Guid>>> RemovedBy(Guid tenantId, Guid organizationId, CancellationToken cancellationToken)
    {
        var read = await _gateways.Execute<IEnumerable<OrganizationAppRemovalRow>>(
            _tables.DataStoreName,
            Query.From<OrganizationAppRemovalRow>(_tables.DataStoreName, _tables.PathName, _tables.RemovalTable)
                .Where("TenantId", tenantId).Where("OrganizationId", organizationId).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            cancellationToken).ConfigureAwait(false);
        return read.IsFailure
            ? read.ToNewResult<HashSet<Guid>>()
            : GenericResult<HashSet<Guid>>.Success([.. read.Value!.Select(row => row.AppId)]);
    }
}
