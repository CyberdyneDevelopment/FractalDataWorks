using Fdw.Abstractions;
using System;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// The audit entries for organizations made and changed (FDW-1758), at the Organization level with the organization named.
/// </summary>
internal static class OrganizationChangeAudit
{
    private const string OrganizationItemKind = "Organization";

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [AnswersNoCancel]
    [RunsToCompletion("The change is committed; a stop would leave it without its audit record.")]
    internal static Task<Result> Record(IAdministrativeAudit audit, string changeKind, Guid organizationId, string? oldValue, string? newValue)
        => audit.RecordCommitted(
            new AdministrativeChangeEntry(changeKind, OrganizationItemKind, organizationId.ToString(), AdministrativeLevels.ByName("Organization"), organizationId,
                oldValue, newValue, null));
}
