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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Attach(AppLinkRequest request, string app, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var tenant = Tenant();
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } wanted)
            return found.PassUp();

        var has = await TenantHas(tenantValue, wanted, unit, cancellationToken).ConfigureAwait(false);
        if (!has.IsSuccess)
            return has;

        var held = await Links(
            tenantValue, query => query.Where("AppId", wanted.Id).Where("ResourceType", request.Kind).Where("ResourceId", request.Id), unit, cancellationToken)
            .ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue))
            return held.PassUp();

        // Already in the app: there is nothing to write.
        if (heldValue is { Count: > 0 })
            return Result.Succeeded();

        var written = await unit.Write(
            new ConfigurationSaveCommand<AppResourceRow>(
                new AppResourceRow { Id = Guid.CreateVersion7(), TenantId = tenantValue, AppId = wanted.Id, ResourceType = request.Kind, ResourceId = request.Id },
                replacesCurrent: false),
            new DataStoreTarget(_tables.DataStoreName, _tables.PathName, _tables.LinkTable), cancellationToken).ConfigureAwait(false);
        if (written.IsSuccess)
            AppAccessLog<AppLinks>.PutInApp(_logger, request.Kind, request.Name, wanted.Name, tenantValue);

        return written.WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Detach(AppLinkRequest request, string app, CancellationToken cancellationToken = default)
    {
        var tenant = Tenant();
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } wanted)
            return found.PassUp();

        var held = await Links(tenantValue, query => query.Where("AppId", wanted.Id).Where("ResourceType", request.Kind).Where("ResourceId", request.Id), null, cancellationToken)
            .ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue))
            return held.PassUp();

        // Not in the app: there is nothing to remove.
        if (heldValue is not { Count: > 0 })
            return Result.Succeeded();

        var written = await _gateways.Execute<int>(
            _tables.DataStoreName,
            Delete.From(_tables.LinkTable).DataStore(_tables.DataStoreName).Path(_tables.PathName)
                .Where("TenantId", tenantValue).Where("AppId", wanted.Id).Where("ResourceType", request.Kind).Where("ResourceId", request.Id).Build(),
            cancellationToken).ConfigureAwait(false);
        if (written.IsSuccess)
            AppAccessLog<AppLinks>.TakenOutOfApp(_logger, request.Kind, request.Name, wanted.Name, tenantValue);

        return written.WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AppLink>>> AppsOf(AppLinkRequest request, CancellationToken cancellationToken = default)
    {
        var tenant = Tenant();
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<IReadOnlyList<AppLink>>();

        var held = await Links(tenantValue, query => query.Where("ResourceType", request.Kind).Where("ResourceId", request.Id), null, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue) || heldValue is not { } links)
            return held.PassUp<IReadOnlyList<AppLink>>();

        if (links.Count == 0)
            return Result<IReadOnlyList<AppLink>>.Succeeded([]);

        var apps = await _apps.Get(cancellationToken).ConfigureAwait(false);
        return !apps.HasSucceeded(out var appsValue) || appsValue is not { } there
            ? apps.PassUp<IReadOnlyList<AppLink>>()
            : Result<IReadOnlyList<AppLink>>.Succeeded(
                [.. there.Where(app => links.Any(link => link.AppId == app.Id)).OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase).Select(app => new AppLink(app.Id, app.Name))]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<Guid>>> MembersOf(string kind, string app, CancellationToken cancellationToken = default)
    {
        var tenant = Tenant();
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<IReadOnlyList<Guid>>();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } wanted)
            return found.PassUp<IReadOnlyList<Guid>>();

        var held = await Links(tenantValue, query => query.Where("AppId", wanted.Id).Where("ResourceType", kind), null, cancellationToken).ConfigureAwait(false);
        return !held.HasSucceeded(out var heldValue) || heldValue is not { } links
            ? held.PassUp<IReadOnlyList<Guid>>()
            : Result<IReadOnlyList<Guid>>.Succeeded([.. links.Select(link => link.ResourceId)]);
    }

    /// <inheritdoc />
    /// <remarks>The links are read by the list's own query, so an app may hold any number of members.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IFilterNode>> InApp(string kind, string app, CancellationToken cancellationToken = default)
    {
        var tenant = Tenant();
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<IFilterNode>();

        var found = await Find(app, cancellationToken).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue) || foundValue is not { } wanted
            ? found.PassUp<IFilterNode>()
            : Result<IFilterNode>.Succeeded(new RelatedRowsFilter
            {
                TargetContainerName = _tables.LinkTable,
                KeyConditions = [(nameof(AppResourceRow.Id), nameof(AppResourceRow.ResourceId))],
                TargetFilter = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes = [Equal("IsCurrent", true), Equal("IsDeleted", false), Equal("TenantId", tenantValue), Equal("AppId", wanted.Id), Equal("ResourceType", kind)],
                },
            });
    }

    /// <inheritdoc />
    /// <remarks>One write closes every link the caller's session can change, marked deleted, and closes none when the thing is in no app.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Release(AppLinkRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        AppAccessLog<AppLinks>.Releasing(_logger, request.Kind, request.Name);
        return (await unit.Write(
            new ConfigurationRetireCommand(
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["ResourceType"] = request.Kind, ["ResourceId"] = request.Id }, markDeleted: true),
            new DataStoreTarget(_tables.DataStoreName, _tables.PathName, _tables.LinkTable), cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    private static FilterCondition Equal(string column, object value)
        => new() { PropertyName = column, Operator = FilterOperators.ByName("Equal"), Value = value };

    // The tenant the caller acts in: links are that tenant's own.
    [ReturnsResultCodes(51330)]
    private Result<Guid> Tenant()
        => _caller.Current is { IsAuthenticated: true, ActiveTenantId: { } tenantId }
            ? Result<Guid>.Succeeded(tenantId)
            : Failure.From(AppAccessLog<AppLinks>.TenantRequired(_logger));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IAppImplementationConfiguration>> Find(string app, CancellationToken cancellationToken)
        => (await _apps.Get(app, cancellationToken).ConfigureAwait(false))
            .WhenAbsent(() => Failure.From(AppAccessLog<AppLinks>.AppNotFound(_logger, app)));

    // Success when the tenant has a current row for the app.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> TenantHas(Guid tenantId, IAppImplementationConfiguration app, ConfigurationWriteScope? unit, CancellationToken cancellationToken)
    {
        var read = await Read<TenantAppRow>(
            Query.From<TenantAppRow>(_tables.DataStoreName, _tables.PathName, _tables.TenantTable)
                .Where("TenantId", tenantId).Where("AppId", app.Id).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            unit, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } rows)
            return read.PassUp();

        return rows.Any() ? Result.Succeeded() : Failure.From(AppAccessLog<AppLinks>.TenantLacksAppForThing(_logger, app.Name, tenantId));
    }

    // The tenant's links that match. A thing's delete marks its links deleted and leaves the rows, so a read leaves those out.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<AppResourceRow>>> Links(
        Guid tenantId, Func<QueryCommandBuilder<AppResourceRow>, QueryCommandBuilder<AppResourceRow>> narrowed, ConfigurationWriteScope? unit, CancellationToken cancellationToken)
    {
        var read = await Read<AppResourceRow>(
            narrowed(Query.From<AppResourceRow>(_tables.DataStoreName, _tables.PathName, _tables.LinkTable)
                .Where("TenantId", tenantId).Where("IsCurrent", true).Where("IsDeleted", false)).Build(),
            unit, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is not { } rows
            ? read.PassUp<IReadOnlyList<AppResourceRow>>()
            : Result<IReadOnlyList<AppResourceRow>>.Succeeded([.. rows]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IEnumerable<TRow>>> Read<TRow>(DataGatewayCall call, ConfigurationWriteScope? unit, CancellationToken cancellationToken)
        => unit is null
            ? _gateways.Execute<IEnumerable<TRow>>(_tables.DataStoreName, call, cancellationToken)
            : unit.Read<IEnumerable<TRow>>(call.Command, call.Target, cancellationToken);
}
