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
    private async Task<IGenericResult<bool>> WrittenAfterOwner(
        string type, Guid thingId, ConfigurationWriteScope unit, Func<ConfigurationWriteScope, Task<IGenericResult>> write, CancellationToken cancellationToken)
    {
        var allowed = SystemOwnedAllowed(type);
        if (allowed.IsFailure || allowed.Value is not { } owningRow)
            return allowed.ToNewResult<bool>(false);

        var tenant = await OwningTenant(type, thingId, owningRow, unit, cancellationToken).ConfigureAwait(false);
        if (tenant.IsFailure || tenant.Value != AuthConstants.SystemTenantId)
            return tenant.ToNewResult<bool>(false);

        var caller = _authentication.Current?.UserId ?? string.Empty;
        unit.AfterCommit(committed => Elevated(type, thingId, caller, write, committed));
        return GenericResult<bool>.Success(true);
    }

    // The row the type states, when the type states one, the setting (read for the platform only) allows it and the caller administers the platform; null otherwise.
    // The setting is read before the caller is judged, so with it off nothing here depends on the host's administrator role.
    private IGenericResult<DescriptionOwningRow?> SystemOwnedAllowed(string type)
    {
        if (DescriptionTypes.ByName(type).SystemOwnedRow is not { } owningRow
            || _authentication.Current is not { IsAuthenticated: true, IsSystemContext: false } caller)
            return GenericResult<DescriptionOwningRow?>.Success(null);

        var on = SystemOwnedSettingOn();
        if (on.IsFailure || on.Value is not true)
            return on.ToNewResult<DescriptionOwningRow?>(null);

        // A host that registers no administrator role (one without the authorization service type) cannot judge a platform administrator: the write is refused.
        if (_systemRoles is not { } roles)
            return GenericResult<DescriptionOwningRow?>.Failure(
                DescriptionsResultCodes.ByName("SystemRolesNotRegistered"), _logger, ResultDetails.Create("setting", SystemOwnedSetting));

        return GenericResult<DescriptionOwningRow?>.Success(AdministersPlatform(caller, roles) ? owningRow : null);
    }

    private IGenericResult<bool> SystemOwnedSettingOn()
    {
        var read = _settings.Read<string>(SystemOwnedSetting);
        if (read.IsFailure || read.Value is not { } found)
            return read.ToNewResult<bool>();

        object? inForce = null;
        if (found.TryGetValue(out var stated))
            inForce = stated;
        else if (ServiceTypeDefaults.TryResolve(_declaring, SystemOwnedSetting, out var declared))
            inForce = declared;

        var written = Convert.ToString(inForce, CultureInfo.InvariantCulture);
        return bool.TryParse(written, out var on)
            ? GenericResult<bool>.Success(on)
            : GenericResult<bool>.Failure(
                DescriptionsResultCodes.ByName("SystemOwnedAdministrationInvalid"), _logger,
                ResultDetails.Create("setting", SystemOwnedSetting, "value", written ?? string.Empty));
    }

    // A platform administrator holds the administrator role in a session that carries the global-tenant claim: the test the system:admin policy makes.
    private static bool AdministersPlatform(IAuthenticationContext caller, ISystemRoleConfiguration roles)
        => caller.Roles.Contains(roles.AdminRoleName, StringComparer.OrdinalIgnoreCase)
           && caller.Claims.TryGetValue(ClaimDefinitions.globalTenant.Name, out var claim)
           && string.Equals(Convert.ToString(claim, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);

    // The tenant of the thing's own row: its first version's, the tenant it was made in. Read on the thing's own unit, so a row the save just wrote is seen and
    // nothing waits on the save's locks; only the id, the row id and the tenant are read. A row the unit cannot find is a coded failure, never "not the system's".
    private async Task<IGenericResult<Guid>> OwningTenant(
        string type, Guid thingId, DescriptionOwningRow owningRow, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var read = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>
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
            },
            new DataStoreTarget(DescriptionServiceTypes.ConfigurationConnection, owningRow.Path, owningRow.Container),
            cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } rows)
            return read.ToNewResult<Guid>();

        return rows.Select(row => new ConfigurationRow(row).Identifier(TenantColumn)).FirstOrDefault() is { } tenant
            ? GenericResult<Guid>.Success(tenant)
            : GenericResult<Guid>.Failure(
                DescriptionsResultCodes.ByName("OwningRowNotFound"), _logger,
                ResultDetails.Create("type", type, "thingId", thingId.ToString("D"), "container", $"{owningRow.Path}.{owningRow.Container}"));
    }

    // The moved write, in its own unit, with a system session stamped for the system tenant, so its rows stay the system tenant's. Every use is recorded. A failure
    // answers that the thing was saved and its description was not, with the cause inside.
    private async Task<IGenericResult> Elevated(
        string type, Guid thingId, string caller, Func<ConfigurationWriteScope, Task<IGenericResult>> write, CancellationToken cancellationToken)
    {
        DescriptionsLog.SystemOwnedWritten(_logger, caller, type, thingId);
        IGenericResult written;
        using (new SystemAuthenticationContextScope(_authentication, AuthConstants.SystemTenantId))
            written = await _descriptions.InUnit(write, cancellationToken).ConfigureAwait(false);

        return written.IsFailure
            ? GenericResult.Chain(
                DescriptionsResultCodes.ByName("DescriptionNotWrittenAfterOwner"), written, _logger, ResultDetails.Create("type", type, "thingId", thingId.ToString("D")))
            : written;
    }
}
