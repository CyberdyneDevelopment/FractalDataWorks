using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions.Purposes;
using Fdw.Services.Workspaces.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Writes a workspace document (FDW-8981): the bytes to the file store, then the record, the media row and the links to the document record layer, each write with the
/// revision the one before returned; and retires one.
/// </summary>
/// <remarks>
/// The file store and the record store are two systems with no unit across them, so a failure after the bytes are stored is undone by what the service itself can do: the
/// file is removed and a record that was saved is retired (moved to the removed stage). A conflict of the organization's revision is the layer's own failure and is
/// never retried. When the undo fails too, the failure says so, with the cause first, and what is left in place is logged at Error.
/// </remarks>
internal sealed class WorkspaceDocumentWriter
{
    private readonly WorkspaceDocumentSettings _settings;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceDocumentWriter"/> class.</summary>
    /// <param name="settings">The names and the size limit.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceDocumentWriter(WorkspaceDocumentSettings settings, ILogger logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>Writes an upload that was judged.</summary>
    /// <param name="plan">The upload.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>The document as it is listed, or the failure that stopped it, with the undo's failure after it when the undo failed too.</returns>
    public async Task<IGenericResult<WorkspaceDocumentItem>> Write(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken = default)
    {
        var stored = await StoreBytes(plan, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure || stored.Value is not { } media)
            return stored.ToNewResult<WorkspaceDocumentItem>();

        var recorded = await Record(plan, media, cancellationToken).ConfigureAwait(false);
        if (recorded.IsFailure)
            return (await Undo(plan, recorded, cancellationToken).ConfigureAwait(false)).ToNewResult<WorkspaceDocumentItem>();

        WorkspaceDocumentLog.UploadCompleted(_logger, plan.Workspace.Name, plan.Record.Id, plan.Record.Title, media.Length);
        return GenericResult<WorkspaceDocumentItem>.Success(Item(plan, media));
    }

    /// <summary>Retires a document's record: it is saved again in the removed stage, with the revision read just before.</summary>
    /// <param name="store">The organization's document records.</param>
    /// <param name="record">The record as it stands.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or the layer's own failure, a revision conflict included.</returns>
    public async Task<IGenericResult> Retire(IDocumentRecordStore store, IDocumentRecord record, CancellationToken cancellationToken = default)
    {
        var revision = await store.Revisions.Current(record.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (revision.IsFailure || revision.Value is not { } current)
            return revision;

        var removed = new WorkspaceDocumentRecord(
            record.Id, record.OrganizationId, record.DocumentType, record.Title, _settings.RemovedDocumentState, record.EffectiveDate, record.UploadedAt, record.RecordId);
        return await store.Records.Save(record.OrganizationId, removed, current.Revision, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<WorkspaceStoredMedia>> StoreBytes(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken)
    {
        await using var hashing = new HashingReadStream(plan.Upload.Content);
        var command = new UploadCommand(plan.Path, hashing, plan.Upload.ContentType, true, new Dictionary<string, string>(StringComparer.Ordinal));
        var uploaded = await plan.Files.Execute(command, cancellationToken).ConfigureAwait(false);
        if (uploaded.IsFailure || uploaded.Value is not { } info)
            return uploaded.ToNewResult<WorkspaceStoredMedia>();

        WorkspaceDocumentLog.BytesStored(_logger, plan.Workspace.Name, plan.Record.Id, info.Path.Value, info.Length);
        // The size is judged again with the length the store reports: the caller's declared length is only what it said.
        var oversize = WorkspaceDocumentLimit.Check(_settings, info.Length, info.Path.Value, _logger);
        if (oversize.IsFailure)
            return (await Undo(plan, oversize, cancellationToken).ConfigureAwait(false)).ToNewResult<WorkspaceStoredMedia>();

        return GenericResult<WorkspaceStoredMedia>.Success(new WorkspaceStoredMedia(
            Guid.CreateVersion7(), plan.Record.Id, _settings.DocumentFileType, info.Length, hashing.Finish(),
            ConnectionPurposes.ByName("Documents").Name, info.Path, plan.Files.StoredUnder));
    }

    private async Task<IGenericResult<long>> Record(WorkspaceDocumentUploadPlan plan, WorkspaceStoredMedia media, CancellationToken cancellationToken)
    {
        var organization = plan.Workspace.OrganizationId;
        var saved = await plan.Records.Records.Save(organization, plan.Record, plan.Revision, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
            return saved;

        plan.Progress.RecordSaved = true;
        WorkspaceDocumentLog.RecordSaved(_logger, plan.Workspace.Name, plan.Record.Id, saved.Value);
        var added = await plan.Records.Media.Add(organization, media, saved.Value, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
            return added;

        WorkspaceDocumentLog.MediaAdded(_logger, plan.Workspace.Name, plan.Record.Id, added.Value);
        return await Link(plan, added.Value, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<long>> Link(WorkspaceDocumentUploadPlan plan, long revision, CancellationToken cancellationToken)
    {
        var current = revision;
        foreach (var link in plan.Links)
        {
            var added = await plan.Records.Links.Add(link.OrganizationId, link, current, cancellationToken).ConfigureAwait(false);
            if (added.IsFailure)
                return added;

            current = added.Value;
            WorkspaceDocumentLog.Linked(_logger, plan.Workspace.Name, link.DocumentId, link.TargetKind, link.TargetId, link.LinkKind, current);
        }

        return GenericResult<long>.Success(current);
    }

    private async Task<IGenericResult> Undo(WorkspaceDocumentUploadPlan plan, IGenericResult cause, CancellationToken cancellationToken)
    {
        var retracted = await Retract(plan, cancellationToken).ConfigureAwait(false);
        if (retracted.IsSuccess)
        {
            WorkspaceDocumentLog.UploadUndone(_logger, plan.Workspace.Name, plan.Record.Id);
            return cause;
        }

        var notUndone = WorkspaceDocumentLog.UploadNotUndone(
            _logger, plan.Workspace.Name, plan.Record.Id, cause.CurrentMessage ?? string.Empty, retracted.CurrentMessage ?? string.Empty);
        return GenericResult.Failure(new List<IGenericMessage>(cause.Messages) { notUndone });
    }

    private async Task<IGenericResult> Retract(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken)
    {
        var removed = await plan.Files.Execute(new DeleteCommand(plan.Path), cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
            return removed;

        return plan.Progress.RecordSaved
            ? await Retire(plan.Records, plan.Record, cancellationToken).ConfigureAwait(false)
            : GenericResult.Success();
    }

    private WorkspaceDocumentItem Item(WorkspaceDocumentUploadPlan plan, WorkspaceStoredMedia media) =>
        new(
            plan.Record.Id, plan.Record.Title, media.Length, media.ContentHash, plan.Record.UploadedAt, plan.Workspace.Id, plan.Workspace.Name,
            [.. plan.Links.Where(link => string.Equals(link.LinkKind, _settings.SubjectLinkKind, StringComparison.OrdinalIgnoreCase)).Select(link => new WorkspaceDocumentSubject(link.TargetKind, link.TargetId))]);
}
