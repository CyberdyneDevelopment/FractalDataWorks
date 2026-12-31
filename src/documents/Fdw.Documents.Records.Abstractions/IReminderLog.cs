using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions;

/// <summary>Reads and records the reminders sent about an organization's unsatisfied requirements and late documents (FDW-3395).</summary>
/// <remarks>A missing row is a failed result with a code, never null. FDW names no table: the application's implementation holds the storage.</remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IReminderLog
{
    /// <summary>Lists the reminders sent about a requirement, oldest first.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="requirementId">The requirement's public id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The reminders, or a failure coded <c>DocumentRecordNotFound</c> when the organization has none of that id as the requirement.</returns>
    Task<Result<IReadOnlyList<IReminderEntry>>> List(Guid organizationId, Guid requirementId, CancellationToken cancellationToken = default);

    /// <summary>Lists the reminders sent about a document, oldest first.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="documentId">The document's public id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The reminders, or a failure coded <c>DocumentRecordNotFound</c> when the organization has no document of that id.</returns>
    Task<Result<IReadOnlyList<IReminderEntry>>> ListForDocument(Guid organizationId, Guid documentId, CancellationToken cancellationToken = default);

    /// <summary>Lists the organization's latest reminders, newest first.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="take">How many to list, at least one.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The reminders; an empty list when none was sent.</returns>
    Task<Result<IReadOnlyList<IReminderEntry>>> ListLatest(Guid organizationId, int take, CancellationToken cancellationToken = default);

    /// <summary>Lists the organization's reminders, newest first, a page at a time (FDW-9089).</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="skip">The rows to skip, at least zero.</param>
    /// <param name="take">The rows to take, at least one.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The reminders; an empty list when none was sent.</returns>
    Task<Result<IReadOnlyList<IReminderEntry>>> ListLatest(Guid organizationId, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>Records a reminder that was sent. A log entry changes no record, so it takes no revision.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="entry">The reminder.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success once recorded, or a failure coded <c>DocumentRecordCommandRefused</c> when the reminder is incomplete (no rule name, level, channel, recipient or send time, or neither a requirement nor a document) or an id is not a UUIDv7.</returns>
    Task<Result> Record(Guid organizationId, IReminderEntry entry, CancellationToken cancellationToken = default);
}
