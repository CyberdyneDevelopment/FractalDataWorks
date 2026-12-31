using Fdw.Abstractions;
using System;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// The audit entries for changes to tenants (FDW-1578). Only a platform administrator changes a tenant, so every entry is at the
/// platform level.
/// </summary>
internal static class TenantChangeAudit
{
    private const string TenantItemKind = "Tenant";

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [AnswersNoCancel]
    [RunsToCompletion("The change is committed; a stop would leave it without its audit record.")]
    internal static Task<Result> Record(IAdministrativeAudit audit, string changeKind, Guid tenantId, string? oldValue, string? newValue)
        => audit.RecordCommitted(
            new AdministrativeChangeEntry(changeKind, TenantItemKind, tenantId.ToString(), AdministrativeLevels.ByName("Platform"), null,
                oldValue, newValue, null));
}
