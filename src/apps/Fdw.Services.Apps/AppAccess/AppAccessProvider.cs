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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AppState>>> ForTenant(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var may = await _authority.May(AppAccessRights.TenantRead, new ThingScope(tenantId, null), cancellationToken).ConfigureAwait(false);
        if (!may.IsSuccess)
            return may.PassUp<IReadOnlyList<AppState>>();

        var held = await HeldBy(tenantId, cancellationToken).ConfigureAwait(false);
        return !held.HasSucceeded(out var heldValue)
            ? held.PassUp<IReadOnlyList<AppState>>()
            : await States(_ => true, heldValue!.Contains, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AppState>> SetForTenant(Guid tenantId, string app, bool enabled, CancellationToken cancellationToken = default)
    {
        var may = await _authority.May(AppAccessRights.TenantWrite, new ThingScope(tenantId, null), cancellationToken).ConfigureAwait(false);
        if (!may.IsSuccess)
            return may.PassUp<AppState>();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<AppState>();

        var held = await HeldBy(tenantId, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue))
            return held.PassUp<AppState>();

        if (heldValue!.Contains(foundValue!.Id) != enabled)
        {
            var written = await _gateways.Execute<int>(
                _tables.DataStoreName,
                enabled
                    ? Insert.Into<TenantAppRow>(_tables.TenantTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                        .Value(new TenantAppRow { Id = Guid.CreateVersion7(), TenantId = tenantId, AppId = foundValue.Id })
                    : Delete.From(_tables.TenantTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                        .Where("TenantId", tenantId).Where("AppId", foundValue.Id).Build(),
                cancellationToken).ConfigureAwait(false);
            if (!written.IsSuccess)
                return written.PassUp<AppState>();

            if (enabled)
                AppAccessLog<AppAccessProvider>.TenantGivenApp(_logger, foundValue.Name, tenantId);
            else
                AppAccessLog<AppAccessProvider>.TenantLostApp(_logger, foundValue.Name, tenantId);
        }

        return Result<AppState>.Succeeded(StateOf(foundValue, enabled));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AppState>>> ForOrganization(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var tenant = await _organizations.TenantOf(OrganizationRights.Read, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<IReadOnlyList<AppState>>();

        var held = await HeldBy(tenantValue, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue))
            return held.PassUp<IReadOnlyList<AppState>>();

        var removed = await RemovedBy(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        return !removed.HasSucceeded(out var removedValue)
            ? removed.PassUp<IReadOnlyList<AppState>>()
            : await States(heldValue!.Contains, app => !removedValue!.Contains(app), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AppState>> SetForOrganization(Guid organizationId, string app, bool enabled, CancellationToken cancellationToken = default)
    {
        var tenant = await _organizations.TenantOf(OrganizationRights.Write, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<AppState>();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<AppState>();

        var held = await HeldBy(tenantValue, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue))
            return held.PassUp<AppState>();

        if (!heldValue!.Contains(foundValue!.Id))
            return Failure.From(AppAccessLog<AppAccessProvider>.TenantLacksApp(_logger, foundValue.Name, organizationId, tenantValue));

        var removed = await RemovedBy(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        if (!removed.HasSucceeded(out var removedValue))
            return removed.PassUp<AppState>();

        if (removedValue!.Contains(foundValue.Id) == enabled)
        {
            var written = await _gateways.Execute<int>(
                _tables.DataStoreName,
                enabled
                    ? Delete.From(_tables.RemovalTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                        .Where("OrganizationId", organizationId).Where("AppId", foundValue.Id).Build()
                    : Insert.Into<OrganizationAppRemovalRow>(_tables.RemovalTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                        .Value(new OrganizationAppRemovalRow { Id = Guid.CreateVersion7(), TenantId = tenantValue, OrganizationId = organizationId, AppId = foundValue.Id }),
                cancellationToken).ConfigureAwait(false);
            if (!written.IsSuccess)
                return written.PassUp<AppState>();

            if (enabled)
                AppAccessLog<AppAccessProvider>.OrganizationGivenApp(_logger, foundValue.Name, organizationId);
            else
                AppAccessLog<AppAccessProvider>.OrganizationLostApp(_logger, foundValue.Name, organizationId);
        }

        return Result<AppState>.Succeeded(StateOf(foundValue, enabled));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IAppImplementationConfiguration>>> ForCaller(CancellationToken cancellationToken = default)
    {
        if (_caller.Current is not { IsAuthenticated: true, ActiveTenantId: { } tenantId } caller)
            return Failure.From(AppAccessLog<AppAccessProvider>.CallerRequired(_logger));

        var held = await HeldBy(tenantId, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue))
            return held.PassUp<IReadOnlyList<IAppImplementationConfiguration>>();

        if (caller.ActiveOrgId is not { } organizationId)
            return await Listed(heldValue!.Contains, cancellationToken).ConfigureAwait(false);

        var removed = await RemovedBy(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        return !removed.HasSucceeded(out var removedValue)
            ? removed.PassUp<IReadOnlyList<IAppImplementationConfiguration>>()
            : await Listed(app => heldValue!.Contains(app) && !removedValue!.Contains(app), cancellationToken).ConfigureAwait(false);
    }

    private static AppState StateOf(IAppImplementationConfiguration app, bool enabled) => new(app.Id, app.Name, app.Slug, app.DisplayName, enabled);

    // The apps that are listed, in name order, each on or off.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<AppState>>> States(Func<Guid, bool> listed, Func<Guid, bool> enabled, CancellationToken cancellationToken)
    {
        var apps = await Listed(listed, cancellationToken).ConfigureAwait(false);
        return !apps.HasSucceeded(out var appsValue)
            ? apps.PassUp<IReadOnlyList<AppState>>()
            : Result<IReadOnlyList<AppState>>.Succeeded([.. appsValue!.Select(app => StateOf(app, enabled(app.Id)))]);
    }

    // The apps that are listed, in name order.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IAppImplementationConfiguration>>> Listed(Func<Guid, bool> listed, CancellationToken cancellationToken)
    {
        var apps = await _apps.Get(cancellationToken).ConfigureAwait(false);
        return !apps.HasSucceeded(out var appsValue)
            ? apps.PassUp<IReadOnlyList<IAppImplementationConfiguration>>()
            : Result<IReadOnlyList<IAppImplementationConfiguration>>.Succeeded(
                [.. appsValue!.Where(app => listed(app.Id)).OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase)]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IAppImplementationConfiguration>> Find(string app, CancellationToken cancellationToken)
        => (await _apps.Get(app, cancellationToken).ConfigureAwait(false))
            .WhenAbsent(() => Failure.From(AppAccessLog<AppAccessProvider>.AppNotFound(_logger, app)));

    // The ids of the apps a tenant has.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<HashSet<Guid>>> HeldBy(Guid tenantId, CancellationToken cancellationToken)
    {
        var read = await _gateways.Execute<IEnumerable<TenantAppRow>>(
            _tables.DataStoreName,
            Query.From<TenantAppRow>(_tables.DataStoreName, _tables.PathName, _tables.TenantTable)
                .Where("TenantId", tenantId).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue)
            ? read.PassUp<HashSet<Guid>>()
            : Result<HashSet<Guid>>.Succeeded([.. readValue!.Select(row => row.AppId)]);
    }

    // The ids of the apps an organization took away.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<HashSet<Guid>>> RemovedBy(Guid tenantId, Guid organizationId, CancellationToken cancellationToken)
    {
        var read = await _gateways.Execute<IEnumerable<OrganizationAppRemovalRow>>(
            _tables.DataStoreName,
            Query.From<OrganizationAppRemovalRow>(_tables.DataStoreName, _tables.PathName, _tables.RemovalTable)
                .Where("TenantId", tenantId).Where("OrganizationId", organizationId).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue)
            ? read.PassUp<HashSet<Guid>>()
            : Result<HashSet<Guid>>.Succeeded([.. readValue!.Select(row => row.AppId)]);
    }
}
