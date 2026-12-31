using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>The audit entries of apps switched on and off (FDW-9996, FDW-9997).</summary>
internal static class AppAccessAudit
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Task<Result> Record(
        IAdministrativeAudit audit, bool enabled, IAdministrativeLevel level, string itemId, Guid? organizationId, CancellationToken cancellationToken)
        => audit.Record(
            new AdministrativeChangeEntry(
                enabled ? "AppEnabled" : "AppDisabled", "App", itemId, level, organizationId, enabled ? "Off" : "On", enabled ? "On" : "Off", null),
            cancellationToken);
}
