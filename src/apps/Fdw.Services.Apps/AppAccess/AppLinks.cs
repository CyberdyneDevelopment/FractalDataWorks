using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Logging;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Apps;

/// <summary>Keeps which things are in which apps, over the tables <see cref="AppLinkTables"/> states (FDW-10000).</summary>
/// <remarks>
/// A thing is in an app while the caller's tenant has a row for the two. Rows hold the app's id, which is never used again, so the rows of a deleted app have no effect: only apps
/// that are there are listed.
/// </remarks>
public sealed class AppLinks : IConfigurationAppLinks
{
    private readonly IAppConfigurationProvider _apps;
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly AppLinkTables _tables;
    private readonly IAuthenticationContextAccessor _caller;
    private readonly ILogger<AppLinks> _logger;

    /// <summary>Initializes a new instance of the <see cref="AppLinks"/> class.</summary>
    /// <param name="apps">Reads the apps there are.</param>
    /// <param name="gateways">Supplies the configuration gateway of the tables.</param>
    /// <param name="tables">Where the links are kept.</param>
    /// <param name="caller">Supplies the signed-in person, with the tenant they act in.</param>
    /// <param name="logger">The logger.</param>
    public AppLinks(
        IAppConfigurationProvider apps, IConfigurationGatewayProvider gateways, AppLinkTables tables, IAuthenticationContextAccessor caller, ILogger<AppLinks>? logger)
    {
        _apps = apps;
        _gateways = gateways;
        _tables = tables;
        _caller = caller;
        _logger = logger ?? NullLogger<AppLinks>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Attach(AppLinkRequest request, string app, CancellationToken cancellationToken = default)
        => await Attach(
            request, app, null,
            async row => await _gateways.Execute<int>(
                _tables.DataStoreName, Insert.Into<AppResourceRow>(_tables.LinkTable).DataStore(_tables.DataStoreName).Path(_tables.PathName).Value(row), cancellationToken)
                .ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IGenericResult> Attach(AppLinkRequest request, string app, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => await Attach(
            request, app, unit,
            async row => await unit.Write(
                new ConfigurationSaveCommand<AppResourceRow>(row, replacesCurrent: false),
                new DataStoreTarget(_tables.DataStoreName, _tables.PathName, _tables.LinkTable), cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IGenericResult> Detach(AppLinkRequest request, string app, CancellationToken cancellationToken = default)
    {
        var tenant = Tenant();
        if (tenant.IsFailure)
            return tenant;

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure || found.Value is not { } wanted)
            return found;

        var held = await Links(tenant.Value, query => query.Where("AppId", wanted.Id).Where("ResourceType", request.Kind).Where("ResourceId", request.Id), null, cancellationToken)
            .ConfigureAwait(false);
        if (held.IsFailure || held.Value is not { Count: > 0 })
            return held;

        var written = await _gateways.Execute<int>(
            _tables.DataStoreName,
            Delete.From(_tables.LinkTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                .Where("TenantId", tenant.Value).Where("AppId", wanted.Id).Where("ResourceType", request.Kind).Where("ResourceId", request.Id).Build(),
            cancellationToken).ConfigureAwait(false);
        if (written.IsSuccess)
            AppAccessLog.TakenOutOfApp(_logger, request.Kind, request.Name, wanted.Name, tenant.Value);

        return written;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<AppLink>>> AppsOf(AppLinkRequest request, CancellationToken cancellationToken = default)
    {
        var tenant = Tenant();
        if (tenant.IsFailure)
            return tenant.ToNewResult<IReadOnlyList<AppLink>>();

        var held = await Links(tenant.Value, query => query.Where("ResourceType", request.Kind).Where("ResourceId", request.Id), null, cancellationToken).ConfigureAwait(false);
        if (held.IsFailure || held.Value is not { } links)
            return held.ToNewResult<IReadOnlyList<AppLink>>();

        if (links.Count == 0)
            return GenericResult<IReadOnlyList<AppLink>>.Success([]);

        var apps = await _apps.Get(cancellationToken).ConfigureAwait(false);
        return apps.IsFailure || apps.Value is not { } there
            ? apps.ToNewResult<IReadOnlyList<AppLink>>()
            : GenericResult<IReadOnlyList<AppLink>>.Success(
                [.. there.Where(app => links.Any(link => link.AppId == app.Id)).OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase).Select(app => new AppLink(app.Id, app.Name))]);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<Guid>>> MembersOf(string kind, string app, CancellationToken cancellationToken = default)
    {
        var tenant = Tenant();
        if (tenant.IsFailure)
            return tenant.ToNewResult<IReadOnlyList<Guid>>();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure || found.Value is not { } wanted)
            return found.ToNewResult<IReadOnlyList<Guid>>();

        var held = await Links(tenant.Value, query => query.Where("AppId", wanted.Id).Where("ResourceType", kind), null, cancellationToken).ConfigureAwait(false);
        return held.IsFailure || held.Value is not { } links
            ? held.ToNewResult<IReadOnlyList<Guid>>()
            : GenericResult<IReadOnlyList<Guid>>.Success([.. links.Select(link => link.ResourceId)]);
    }

    /// <inheritdoc />
    /// <remarks>The links are read by the list's own query, so an app may hold any number of members.</remarks>
    public async Task<IGenericResult<IFilterNode>> InApp(string kind, string app, CancellationToken cancellationToken = default)
    {
        var tenant = Tenant();
        if (tenant.IsFailure)
            return tenant.ToNewResult<IFilterNode>();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        return found.IsFailure || found.Value is not { } wanted
            ? found.ToNewResult<IFilterNode>()
            : GenericResult<IFilterNode>.Success(new RelatedRowsFilter
            {
                TargetContainerName = _tables.LinkTable,
                KeyConditions = [(nameof(AppResourceRow.Id), nameof(AppResourceRow.ResourceId))],
                TargetFilter = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes = [Equal("IsCurrent", true), Equal("IsDeleted", false), Equal("TenantId", tenant.Value), Equal("AppId", wanted.Id), Equal("ResourceType", kind)],
                },
            });
    }

    /// <inheritdoc />
    /// <remarks>One write closes every link the caller's session can change, marked deleted, and closes none when the thing is in no app.</remarks>
    public async Task<IGenericResult> Release(AppLinkRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        AppAccessLog.Releasing(_logger, request.Kind, request.Name);
        return await unit.Write(
            new ConfigurationRetireCommand(
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["ResourceType"] = request.Kind, ["ResourceId"] = request.Id }, markDeleted: true),
            new DataStoreTarget(_tables.DataStoreName, _tables.PathName, _tables.LinkTable), cancellationToken).ConfigureAwait(false);
    }

    // Puts the thing in the app, reading in the unit when there is one.
    private async Task<IGenericResult> Attach(
        AppLinkRequest request, string app, ConfigurationWriteScope? unit, Func<AppResourceRow, Task<IGenericResult>> write, CancellationToken cancellationToken)
    {
        var tenant = Tenant();
        if (tenant.IsFailure)
            return tenant;

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure || found.Value is not { } wanted)
            return found;

        var has = await TenantHas(tenant.Value, wanted, unit, cancellationToken).ConfigureAwait(false);
        if (has.IsFailure)
            return has;

        var held = await Links(
            tenant.Value, query => query.Where("AppId", wanted.Id).Where("ResourceType", request.Kind).Where("ResourceId", request.Id), unit, cancellationToken)
            .ConfigureAwait(false);
        if (held.IsFailure || held.Value is { Count: > 0 })
            return held;

        var written = await write(
            new AppResourceRow { Id = Guid.CreateVersion7(), TenantId = tenant.Value, AppId = wanted.Id, ResourceType = request.Kind, ResourceId = request.Id }).ConfigureAwait(false);
        if (written.IsSuccess)
            AppAccessLog.PutInApp(_logger, request.Kind, request.Name, wanted.Name, tenant.Value);

        return written;
    }

    private static FilterCondition Equal(string column, object value)
        => new() { PropertyName = column, Operator = FilterOperators.ByName("Equal"), Value = value };

    // The tenant the caller acts in: links are that tenant's own.
    private IGenericResult<Guid> Tenant()
        => _caller.Current is { IsAuthenticated: true, ActiveTenantId: { } tenantId }
            ? GenericResult<Guid>.Success(tenantId)
            : GenericResult<Guid>.Failure(AppAccessLog.TenantRequired(_logger));

    private async Task<IGenericResult<IAppImplementationConfiguration>> Find(string app, CancellationToken cancellationToken)
        => (await _apps.Get(app, cancellationToken).ConfigureAwait(false))
            .WhenAbsent(() => GenericResult<IAppImplementationConfiguration>.Failure(AppAccessLog.AppNotFound(_logger, app)));

    // Success when the tenant has a current row for the app.
    private async Task<IGenericResult> TenantHas(Guid tenantId, IAppImplementationConfiguration app, ConfigurationWriteScope? unit, CancellationToken cancellationToken)
    {
        var read = await Read<TenantAppRow>(
            Query.From<TenantAppRow>(_tables.DataStoreName, _tables.PathName, _tables.TenantTable)
                .Where("TenantId", tenantId).Where("AppId", app.Id).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            unit, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } rows)
            return read;

        return rows.Any() ? GenericResult.Success() : GenericResult.Failure(AppAccessLog.TenantLacksAppForThing(_logger, app.Name, tenantId));
    }

    // The tenant's links that match. A thing's delete marks its links deleted and leaves the rows, so a read leaves those out.
    private async Task<IGenericResult<IReadOnlyList<AppResourceRow>>> Links(
        Guid tenantId, Func<QueryCommandBuilder<AppResourceRow>, QueryCommandBuilder<AppResourceRow>> narrowed, ConfigurationWriteScope? unit, CancellationToken cancellationToken)
    {
        var read = await Read<AppResourceRow>(
            narrowed(Query.From<AppResourceRow>(_tables.DataStoreName, _tables.PathName, _tables.LinkTable)
                .Where("TenantId", tenantId).Where("IsCurrent", true).Where("IsDeleted", false)).Build(),
            unit, cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is not { } rows
            ? read.ToNewResult<IReadOnlyList<AppResourceRow>>()
            : GenericResult<IReadOnlyList<AppResourceRow>>.Success([.. rows]);
    }

    private Task<IGenericResult<IEnumerable<TRow>>> Read<TRow>(DataGatewayCall call, ConfigurationWriteScope? unit, CancellationToken cancellationToken)
        => unit is null
            ? _gateways.Execute<IEnumerable<TRow>>(_tables.DataStoreName, call, cancellationToken)
            : unit.Read<IEnumerable<TRow>>(call.Command, call.Target, cancellationToken);
}
