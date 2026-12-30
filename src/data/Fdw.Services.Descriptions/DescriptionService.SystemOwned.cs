using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Descriptions.Logging;
using Fdw.Services.Descriptions.Results;
using Fdw.Services.Settings;

namespace Fdw.Services.Descriptions;

// A platform administrator's write of a description of a thing the system tenant owns (FDW-8411). The description of a thing is written in the unit of the thing's
// own save, whose connection carries the caller's session, and the database's write rule refuses a system-tenant row to every user session. So, only when the
// setting allows it, the caller administers the platform, the type states where its things' rows are, and the thing's own row belongs to the system tenant, the
// write is moved out of that unit into one of its own, opened with a system session stamped for the system tenant, after the thing's unit commits. Whose a thing
// is, is read from its own row, never from whether its description is hidden from the caller. Nothing else changes for anyone.
public sealed partial class DescriptionService
{
    private const string SystemOwnedSetting = SettingDefinitions.SystemOwnedDescriptionAdministration;
    private const string TenantColumn = "TenantId";
    private const string RowIdColumn = "RowId";

    // Moves the description write of a system-owned thing out of the thing's unit when that is allowed; answers whether it did.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> WrittenAfterOwner(
        string type, Guid thingId, ConfigurationWriteScope unit, Func<ConfigurationWriteScope, Task<Result>> write, CancellationToken cancellationToken)
    {
        var allowed = await SystemOwnedAllowed(type, cancellationToken).ConfigureAwait(false);
        if (allowed.IsFailure || allowed.IsCancelled)
            return allowed.PassUp<bool>();

        if (!allowed.HasSucceeded(out var allowedValue) || allowedValue is not { } owningRow)
            return Result<bool>.Succeeded(false);

        var tenant = await OwningTenant(type, thingId, owningRow, unit, cancellationToken).ConfigureAwait(false);
        if (tenant.IsFailure || tenant.IsCancelled)
            return tenant.PassUp<bool>();

        if (!tenant.HasSucceeded(out var tenantValue) || tenantValue != AuthConstants.SystemTenantId)
            return Result<bool>.Succeeded(false);

        var caller = _authentication.Current?.UserId ?? string.Empty;
        unit.AfterCommit(committed => Elevated(type, thingId, caller, write, committed));
        return Result<bool>.Succeeded(true);
    }

    // The row the type states, when the type states one, the setting (read for the platform only) allows it and the caller administers the platform; null otherwise.
    // The setting is read before the caller is judged, so with it off nothing here depends on the host's administrator role.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DescriptionOwningRow?>> SystemOwnedAllowed(string type, CancellationToken cancellationToken)
    {
        if (DescriptionTypes.ByName(type).SystemOwnedRow is not { } owningRow
            || _authentication.Current is not { IsAuthenticated: true, IsSystemContext: false } caller)
            return Result<DescriptionOwningRow?>.NoValue();

        var on = await SystemOwnedSettingOn(cancellationToken).ConfigureAwait(false);
        if (on.IsFailure || on.IsCancelled)
            return on.PassUp<DescriptionOwningRow?>();

        if (!on.HasSucceeded(out var onValue) || onValue is not true)
            return Result<DescriptionOwningRow?>.NoValue();

        // A host that registers no administrator role (one without the authorization service type) cannot judge a platform administrator: the write is refused.
        if (_systemRoles is not { } roles)
            return Failure.From(DescriptionsResultCodes.ByName("SystemRolesNotRegistered"), _logger, ResultDetails.Create("setting", SystemOwnedSetting));

        return AdministersPlatform(caller, roles) ? Result<DescriptionOwningRow?>.Succeeded(owningRow) : Result<DescriptionOwningRow?>.NoValue();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> SystemOwnedSettingOn(CancellationToken cancellationToken)
    {
        var read = await _settings.Read<string>(SystemOwnedSetting, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } found)
            return read.PassUp<bool>();

        object? inForce = null;
        if (found.TryGetValue(out var stated))
            inForce = stated;
        else if (ServiceTypeDefaults.TryResolve(_declaring, SystemOwnedSetting, out var declared))
            inForce = declared;

        var written = Convert.ToString(inForce, CultureInfo.InvariantCulture);
        return bool.TryParse(written, out var on)
            ? Result<bool>.Succeeded(on)
            : Failure.From(DescriptionsResultCodes.ByName("SystemOwnedAdministrationInvalid"), _logger, ResultDetails.Create("setting", SystemOwnedSetting, "value", written ?? string.Empty));
    }

    // A platform administrator holds the administrator role in a session that carries the global-tenant claim: the test the system:admin policy makes.
    private static bool AdministersPlatform(IAuthenticationContext caller, ISystemRoleConfiguration roles)
        => caller.Roles.Contains(roles.AdminRoleName, StringComparer.OrdinalIgnoreCase)
           && caller.Claims.TryGetValue(ClaimDefinitions.globalTenant.Name, out var claim)
           && string.Equals(Convert.ToString(claim, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);

    // The tenant of the thing's own row: its first version's, the tenant it was made in. Read on the thing's own unit first, so a row the save just wrote is seen and
    // nothing waits on the save's locks; only the id, the row id and the tenant are read. A row the unit cannot find is read once more in the system scope (FDW-9431),
    // because a row policy hides a system-tenant row from the caller's session; only a system-tenant row found there counts. A row found nowhere, or found only in
    // another tenant, is a coded failure, never "not the system's".
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> OwningTenant(
        string type, Guid thingId, DescriptionOwningRow owningRow, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var target = new DataStoreTarget(DescriptionServiceTypes.ConfigurationConnection, owningRow.Path, owningRow.Container);
        var read = await unit.Read<IEnumerable<Dictionary<string, object?>>>(OwningRowQuery(thingId), target, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } rows)
            return read.PassUp<Guid>();

        if (TenantOf(rows) is { } tenant)
            return Result<Guid>.Succeeded(tenant);

        var system = await HeldBySystemTenant(type, thingId, target, cancellationToken).ConfigureAwait(false);
        if (system.IsFailure || system.IsCancelled)
            return system.PassUp<Guid>();

        return system.HasSucceeded(out var heldBySystem) && heldBySystem
            ? Result<Guid>.Succeeded(AuthConstants.SystemTenantId)
            : Failure.From(DescriptionsResultCodes.ByName("OwningRowNotFound"), _logger, ResultDetails.Create("type", type, "thingId", thingId.ToString("D"), "container", $"{owningRow.Path}.{owningRow.Container}"));
    }

    // Whether the system tenant owns the thing's row, read in a system session for the system tenant on a connection of its own (FDW-9431). The read sees only
    // committed rows; no lock of the caller's unit can be on a system-tenant row, because the unit could not touch one. Nothing of another tenant's row is answered,
    // and the read is never cached, so no other session is ever served what a system session read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> HeldBySystemTenant(string type, Guid thingId, DataStoreTarget target, CancellationToken cancellationToken)
    {
        var gateway = _gateways.Get(DescriptionServiceTypes.ConfigurationConnection);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } configuration)
            return gateway.PassUp<bool>();

        DescriptionsLog<DescriptionService>.OwningRowReadInSystemScope(_logger, type, thingId);
        Result<IEnumerable<Dictionary<string, object?>>> read;
        using (new SystemAuthenticationContextScope(_authentication, AuthConstants.SystemTenantId))
            read = await configuration.Execute<IEnumerable<Dictionary<string, object?>>>(OwningRowQuery(thingId), target, useCache: false, cancellationToken).ConfigureAwait(false);

        if (!read.HasSucceeded(out var rowsValue) || rowsValue is not { } rows)
            return read.PassUp<bool>();

        return Result<bool>.Succeeded(TenantOf(rows) == AuthConstants.SystemTenantId);
    }

    // The first version of the thing's row: its id, row id and tenant only.
    private static QueryCommand<Dictionary<string, object?>> OwningRowQuery(Guid thingId) => new()
    {
        Filter = new FilterExpression { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = [Equal("Id", thingId)] } },
        Projection = new ProjectionExpression
        {
            Fields = [new ProjectionField { PropertyName = "Id" }, new ProjectionField { PropertyName = RowIdColumn }, new ProjectionField { PropertyName = TenantColumn }],
        },
        Ordering = new OrderingExpression
        {
            OrderedFields = [new OrderedField { PropertyName = RowIdColumn, Direction = SortDirections.ByName("Ascending") }],
        },
        Paging = new PagingExpression { Skip = 0, Take = 1 },
    };

    private static Guid? TenantOf(IEnumerable<Dictionary<string, object?>> rows)
        => rows.Select(row => new ConfigurationRow(row).Identifier(TenantColumn)).FirstOrDefault();

    // The moved write, in its own unit, with a system session stamped for the system tenant, so its rows stay the system tenant's. Every use is recorded. A failure
    // answers that the thing was saved and its description was not, with the cause inside.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Elevated(
        string type, Guid thingId, string caller, Func<ConfigurationWriteScope, Task<Result>> write, CancellationToken cancellationToken)
    {
        DescriptionsLog<DescriptionService>.SystemOwnedWritten(_logger, caller, type, thingId);
        Result written;
        using (new SystemAuthenticationContextScope(_authentication, AuthConstants.SystemTenantId))
            written = await _descriptions.InUnit(write, cancellationToken).ConfigureAwait(false);

        return !written.IsSuccess
            ? written.Chain(DescriptionsResultCodes.ByName("DescriptionNotWrittenAfterOwner"), _logger, ResultDetails.Create("type", type, "thingId", thingId.ToString("D")))
            : written;
    }
}
