using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Multitenancy;

/// <summary>
/// Reads and writes the features switched on for tenants and organizations, over the tables named by <see cref="FeatureTables"/> (FDW-1580).
/// </summary>
/// <remarks>
/// A feature is on for a tenant while it has a row in the tenant table, and on for an organization while the tenant also has a row for it
/// in the organization table. Switching off deletes the row, because the tenant provider reads every row of the tenant table as an
/// enabled feature. Every call first asks whether the caller holds the right for what it names (<see cref="FeatureScope"/>): the organization
/// calls <c>organizations:read</c> or <c>organizations:write</c> for the organization, the two tenant calls <c>tenants:read</c> or
/// <c>tenants:write</c> for the whole company.
/// </remarks>
public sealed class FeatureEnablement : IFeatureEnablement
{
    private const string TenantLevel = "tenant";
    private const string OrganizationLevel = "organization";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly FeatureTables _tables;
    private readonly IOrganizationScope _scope;
    private readonly IScopeAuthority _authority;
    private readonly ILogger<FeatureEnablement> _logger;

    /// <summary>Initializes a new instance of the <see cref="FeatureEnablement"/> class.</summary>
    /// <param name="gateways">Supplies the configuration gateway of the tables.</param>
    /// <param name="tables">Names the store, path and tables the switches are kept in.</param>
    /// <param name="organizations">Says whether the caller holds a right for an organization, and which tenant it is in.</param>
    /// <param name="authority">Says whether the caller holds a right for a whole company.</param>
    /// <param name="logger">The logger.</param>
    public FeatureEnablement(
        IConfigurationGatewayProvider gateways, FeatureTables tables, IOrganizationScope organizations, IScopeAuthority authority,
        ILogger<FeatureEnablement>? logger)
    {
        _gateways = gateways;
        _tables = tables;
        _logger = logger ?? NullLogger<FeatureEnablement>.Instance;
        _scope = organizations;
        _authority = authority;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<FeatureState>>> ForTenant(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var may = await _authority.May(FeatureScope.TenantReadRight, new ThingScope(tenantId, null), cancellationToken).ConfigureAwait(false);
        return !may.IsSuccess
            ? may.PassUp<IReadOnlyList<FeatureState>>()
            : await TenantStates(tenantId, cancellationToken).ConfigureAwait(false);
    }

    // The features of a tenant, with the check already made.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<FeatureState>>> TenantStates(Guid tenantId, CancellationToken cancellationToken)
    {
        var tenantRows = await TenantRows(tenantId, cancellationToken).ConfigureAwait(false);
        return !tenantRows.HasSucceeded(out var tenantRowsValue) || tenantRowsValue is not { } rows
            ? tenantRows.PassUp<IReadOnlyList<FeatureState>>()
            : Result<IReadOnlyList<FeatureState>>.Succeeded([.. Features.All().Select(feature => TenantState(feature, rows))]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<FeatureState>>> ForOrganization(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(FeatureScope.ReadRight, organizationId, cancellationToken).ConfigureAwait(false);
        return !tenant.HasSucceeded(out var tenantValue)
            ? tenant.PassUp<IReadOnlyList<FeatureState>>()
            : await StatesOf(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
    }

    // The features of an organization of a tenant, with the check already made.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<FeatureState>>> StatesOf(Guid tenantId, Guid organizationId, CancellationToken cancellationToken)
    {
        var tenantRows = await TenantRows(tenantId, cancellationToken).ConfigureAwait(false);
        if (!tenantRows.HasSucceeded(out var tenantRowsValue) || tenantRowsValue is not { } tenant)
        {
            return tenantRows.PassUp<IReadOnlyList<FeatureState>>();
        }

        var organizationRows = await OrganizationRows(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        return !organizationRows.HasSucceeded(out var organizationRowsValue) || organizationRowsValue is not { } organization
            ? organizationRows.PassUp<IReadOnlyList<FeatureState>>()
            : Result<IReadOnlyList<FeatureState>>.Succeeded([.. Features.All().Select(feature => OrganizationState(feature, tenant, organization))]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<FeatureState>> SetForTenant(Guid tenantId, string featureName, bool enabled, CancellationToken cancellationToken = default)
    {
        var may = await _authority.May(FeatureScope.TenantWriteRight, new ThingScope(tenantId, null), cancellationToken).ConfigureAwait(false);
        if (!may.IsSuccess)
        {
            return may.PassUp<FeatureState>();
        }

        var feature = Features.ByName(featureName);
        if (feature.IsEmpty)
        {
            return Failure.From(FeatureEnablementLog<FeatureEnablement>.FeatureNotFound(_logger, featureName));
        }

        var tenantRows = await TenantRows(tenantId, cancellationToken).ConfigureAwait(false);
        if (!tenantRows.HasSucceeded(out var tenantRowsValue) || tenantRowsValue is not { } rows)
        {
            return tenantRows.PassUp<FeatureState>();
        }

        var refused = await SwitchTenant(tenantId, feature.Name, enabled, rows, cancellationToken).ConfigureAwait(false);
        // A write that did not succeed passes up whole, so a cancel stays cancelled (FDW-6830).
        if (!refused.IsSuccess)
        {
            return refused.PassUp<FeatureState>();
        }

        var after = await TenantStates(tenantId, cancellationToken).ConfigureAwait(false);
        return !after.HasSucceeded(out var afterValue) || afterValue is not { } states
            ? after.PassUp<FeatureState>()
            : Result<FeatureState>.Succeeded(states.Single(state => Same(state.Name, feature.Name)));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<FeatureState>> SetForOrganization(
        Guid organizationId, string featureName, bool enabled, CancellationToken cancellationToken = default)
    {
        var scoped = await _scope.TenantOf(FeatureScope.WriteRight, organizationId, cancellationToken).ConfigureAwait(false);
        if (!scoped.HasSucceeded(out var scopedValue))
        {
            return scoped.PassUp<FeatureState>();
        }

        var tenantId = scopedValue;
        var feature = Features.ByName(featureName);
        if (feature.IsEmpty)
        {
            return Failure.From(FeatureEnablementLog<FeatureEnablement>.FeatureNotFound(_logger, featureName));
        }

        var tenantRows = await TenantRows(tenantId, cancellationToken).ConfigureAwait(false);
        if (!tenantRows.HasSucceeded(out var tenantRowsValue) || tenantRowsValue is not { } tenant)
        {
            return tenantRows.PassUp<FeatureState>();
        }

        if (enabled && !tenant.Any(row => Same(row.Feature, feature.Name)))
        {
            return Failure.From(FeatureEnablementLog<FeatureEnablement>.NotEnabledForTenant(_logger, feature.Name, organizationId, tenantId));
        }

        var organizationRows = await OrganizationRows(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        if (!organizationRows.HasSucceeded(out var organizationRowsValue) || organizationRowsValue is not { } organization)
        {
            return organizationRows.PassUp<FeatureState>();
        }

        var refused = await SwitchOrganization(tenantId, organizationId, feature.Name, enabled, organization, cancellationToken).ConfigureAwait(false);
        // A write that did not succeed passes up whole, so a cancel stays cancelled (FDW-6830).
        if (!refused.IsSuccess)
        {
            return refused.PassUp<FeatureState>();
        }

        var after = await StatesOf(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        return !after.HasSucceeded(out var afterValue) || afterValue is not { } states
            ? after.PassUp<FeatureState>()
            : Result<FeatureState>.Succeeded(states.Single(state => Same(state.Name, feature.Name)));
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static FeatureState TenantState(IFeature feature, IReadOnlyList<TenantFeatureRow> tenant)
    {
        var on = tenant.Any(row => Same(row.Feature, feature.Name));
        return new FeatureState(feature.Name, feature.DisplayName, feature.Description, on, on ? null : FeatureState.PlatformLevel);
    }

    private static FeatureState OrganizationState(IFeature feature, IReadOnlyList<TenantFeatureRow> tenant, IReadOnlyList<OrganizationFeatureRow> organization)
    {
        if (!tenant.Any(row => Same(row.Feature, feature.Name)))
        {
            return new FeatureState(feature.Name, feature.DisplayName, feature.Description, false, FeatureState.PlatformLevel);
        }

        var on = organization.Any(row => Same(row.Feature, feature.Name));
        return new FeatureState(feature.Name, feature.DisplayName, feature.Description, on, on ? null : FeatureState.TenantLevel);
    }

    // The refusal for a switch that could not be written, or null; a switch to the state a feature is already in writes nothing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SwitchTenant(
        Guid tenantId, string feature, bool enabled, IReadOnlyList<TenantFeatureRow> rows, CancellationToken cancellationToken)
    {
        var present = rows.Any(row => Same(row.Feature, feature));
        if (enabled == present)
        {
            return Result.Succeeded();
        }

        var gateway = Gateway();
        if (gateway.IsCancelled) return gateway.WithoutValue();

        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } resolved)
        {
            return gateway.Caused(FeatureEnablementLog<FeatureEnablement>.WriteFailed(_logger, $"The feature '{feature}' of tenant '{tenantId}'", gateway.CurrentMessage)).PassUp();
        }

        var written = enabled
            ? await resolved.Execute<int>(
                Insert.Into<TenantFeatureRow>(_tables.TenantTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                    .Value(new TenantFeatureRow { Id = Guid.CreateVersion7(), TenantId = tenantId, Feature = feature }),
                cancellationToken).ConfigureAwait(false)
            : await resolved.Execute<int>(
                Delete.From(_tables.TenantTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                    .Where("TenantId", tenantId).Where("Feature", feature).Build(),
                cancellationToken).ConfigureAwait(false);
        if (written.IsCancelled) return written.WithoutValue();

        if (!written.HasSucceeded(out _))
        {
            return written.Caused(FeatureEnablementLog<FeatureEnablement>.WriteFailed(_logger, $"The feature '{feature}' of tenant '{tenantId}'", written.CurrentMessage)).WithoutValue();
        }

        LogSwitched(enabled, feature, TenantLevel, tenantId);
        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SwitchOrganization(
        Guid tenantId, Guid organizationId, string feature, bool enabled, IReadOnlyList<OrganizationFeatureRow> rows, CancellationToken cancellationToken)
    {
        var present = rows.Any(row => Same(row.Feature, feature));
        if (enabled == present)
        {
            return Result.Succeeded();
        }

        var gateway = Gateway();
        if (gateway.IsCancelled) return gateway.WithoutValue();

        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } resolved)
        {
            return gateway.Caused(FeatureEnablementLog<FeatureEnablement>.WriteFailed(_logger, $"The feature '{feature}' of organization '{organizationId}'", gateway.CurrentMessage)).PassUp();
        }

        var written = enabled
            ? await resolved.Execute<int>(
                Insert.Into<OrganizationFeatureRow>(_tables.OrganizationTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                    .Value(new OrganizationFeatureRow { Id = Guid.CreateVersion7(), TenantId = tenantId, OrganizationId = organizationId, Feature = feature }),
                cancellationToken).ConfigureAwait(false)
            : await resolved.Execute<int>(
                Delete.From(_tables.OrganizationTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                    .Where("OrganizationId", organizationId).Where("Feature", feature).Build(),
                cancellationToken).ConfigureAwait(false);
        if (written.IsCancelled) return written.WithoutValue();

        if (!written.HasSucceeded(out _))
        {
            return written.Caused(FeatureEnablementLog<FeatureEnablement>.WriteFailed(_logger, $"The feature '{feature}' of organization '{organizationId}'", written.CurrentMessage)).WithoutValue();
        }

        LogSwitched(enabled, feature, OrganizationLevel, organizationId);
        return Result.Succeeded();
    }

    private void LogSwitched(bool enabled, string feature, string level, Guid id)
    {
        if (enabled)
        {
            FeatureEnablementLog<FeatureEnablement>.Enabled(_logger, feature, level, id);
            return;
        }

        FeatureEnablementLog<FeatureEnablement>.Disabled(_logger, feature, level, id);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IConfigurationGateway> Gateway() => _gateways.Get(_tables.DataStoreName);

    // Why only current rows that are not deleted: a switch-off here deletes the row, but a row that a seed, a script or a configuration write marked deleted or
    // replaced is still in the table, and every row read counts as the feature switched on.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<TenantFeatureRow>>> TenantRows(Guid tenantId, CancellationToken cancellationToken)
    {
        var gateway = Gateway();
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (gateway.IsCancelled)
            return gateway.PassUp<IReadOnlyList<TenantFeatureRow>>();

        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } resolved)
        {
            return gateway.Caused(FeatureEnablementLog<FeatureEnablement>.ReadFailed(_logger, $"The features of tenant '{tenantId}'", gateway.CurrentMessage)).PassUp<IReadOnlyList<TenantFeatureRow>>();
        }

        var read = await resolved.Execute<IEnumerable<TenantFeatureRow>>(
            Query.From<TenantFeatureRow>(_tables.DataStoreName, _tables.PathName, _tables.TenantTable)
                .Where("TenantId", tenantId).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled) return read.PassUp<IReadOnlyList<TenantFeatureRow>>();

        return read.HasSucceeded(out var readValue) && readValue is { } rows
            ? Result<IReadOnlyList<TenantFeatureRow>>.Succeeded([.. rows])
            : read.Caused(FeatureEnablementLog<FeatureEnablement>.ReadFailed(_logger, $"The features of tenant '{tenantId}'", read.CurrentMessage)).PassUp<IReadOnlyList<TenantFeatureRow>>();
    }

    // Why only current rows that are not deleted: as for the rows of a tenant.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<OrganizationFeatureRow>>> OrganizationRows(
        Guid tenantId, Guid organizationId, CancellationToken cancellationToken)
    {
        var gateway = Gateway();
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (gateway.IsCancelled)
            return gateway.PassUp<IReadOnlyList<OrganizationFeatureRow>>();

        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } resolved)
        {
            return gateway.Caused(FeatureEnablementLog<FeatureEnablement>.ReadFailed(_logger, $"The features of organization '{organizationId}'", gateway.CurrentMessage)).PassUp<IReadOnlyList<OrganizationFeatureRow>>();
        }

        var read = await resolved.Execute<IEnumerable<OrganizationFeatureRow>>(
            Query.From<OrganizationFeatureRow>(_tables.DataStoreName, _tables.PathName, _tables.OrganizationTable)
                .Where("TenantId", tenantId).Where("OrganizationId", organizationId).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled) return read.PassUp<IReadOnlyList<OrganizationFeatureRow>>();

        return read.HasSucceeded(out var readValue) && readValue is { } rows
            ? Result<IReadOnlyList<OrganizationFeatureRow>>.Succeeded([.. rows])
            : read.Caused(FeatureEnablementLog<FeatureEnablement>.ReadFailed(_logger, $"The features of organization '{organizationId}'", read.CurrentMessage)).PassUp<IReadOnlyList<OrganizationFeatureRow>>();
    }
}
