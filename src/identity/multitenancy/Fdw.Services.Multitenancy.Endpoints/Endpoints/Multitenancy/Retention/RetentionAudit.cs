using Fdw.Abstractions;
using System;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// The audit entries for retention policies, legal holds and documents ended by the retention job (FDW-1575), at the Organization level
/// with the organization named.
/// </summary>
internal static class RetentionAudit
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [AnswersNoCancel]
    [RunsToCompletion("The change is committed; a stop would leave it without its audit record.")]
    internal static Task<Result> Record(IAdministrativeAudit audit, string changeKind, string itemKind, string itemId, Guid organizationId,
        string? oldValue, string? newValue, string? reason)
        => audit.RecordCommitted(
            new AdministrativeChangeEntry(changeKind, itemKind, itemId, AdministrativeLevels.ByName("Organization"), organizationId, oldValue, newValue, reason));
}
