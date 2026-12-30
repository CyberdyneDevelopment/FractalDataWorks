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
    private readonly ILogger<WorkspaceDocuments> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceDocumentWriter"/> class.</summary>
    /// <param name="settings">The names and the size limit.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceDocumentWriter(WorkspaceDocumentSettings settings, ILogger<WorkspaceDocuments> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>Writes an upload that was judged.</summary>
    /// <param name="plan">The upload.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>The document as it is listed, or the failure that stopped it, with the undo's failure after it when the undo failed too.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WorkspaceDocumentItem>> Write(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken = default)
    {
        var stored = await StoreBytes(plan, cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue) || storedValue is not { } media)
            return stored.PassUp<WorkspaceDocumentItem>();

        var recorded = await Record(plan, media, cancellationToken).ConfigureAwait(false);
        if (!recorded.IsSuccess)
            return (await Undo(plan, recorded.PassUp(), cancellationToken).ConfigureAwait(false)).PassUp<WorkspaceDocumentItem>();

        WorkspaceDocumentLog<WorkspaceDocuments>.UploadCompleted(_logger, plan.Workspace.Name, plan.Record.Id, plan.Record.Title, media.Length);
        return Result<WorkspaceDocumentItem>.Succeeded(Item(plan, media));
    }

    /// <summary>Retires a document's record: it is saved again in the removed stage, with the revision read just before.</summary>
    /// <param name="store">The organization's document records.</param>
    /// <param name="record">The record as it stands.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or the layer's own failure, a revision conflict included.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Retire(IDocumentRecordStore store, IDocumentRecord record, CancellationToken cancellationToken = default)
    {
        var revision = await store.Revisions.Current(record.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (!revision.HasSucceeded(out var revisionValue) || revisionValue is not { } current)
            return revision.PassUp();

        var removed = new WorkspaceDocumentRecord(
            record.Id, record.OrganizationId, record.DocumentType, record.Title, _settings.RemovedDocumentState, record.EffectiveDate, record.UploadedAt, record.RecordId);
        return (await store.Records.Save(record.OrganizationId, removed, current.Revision, cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WorkspaceStoredMedia>> StoreBytes(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken)
    {
        await using var hashing = new HashingReadStream(plan.Upload.Content);
        var command = new UploadCommand(plan.Path, hashing, plan.Upload.ContentType, true, new Dictionary<string, string>(StringComparer.Ordinal));
        var uploaded = await plan.Files.Execute(command, cancellationToken).ConfigureAwait(false);
        if (!uploaded.HasSucceeded(out var uploadedValue) || uploadedValue is not { } info)
            return uploaded.PassUp<WorkspaceStoredMedia>();

        WorkspaceDocumentLog<WorkspaceDocuments>.BytesStored(_logger, plan.Workspace.Name, plan.Record.Id, info.Path.Value, info.Length);
        // The size is judged again with the length the store reports: the caller's declared length is only what it said.
        var oversize = WorkspaceDocumentLimit.Check(_settings, info.Length, info.Path.Value, _logger);
        if (oversize.IsCancelled)
            return oversize.PassUp<WorkspaceStoredMedia>();
        if (!oversize.IsSuccess)
            return (await Undo(plan, oversize, cancellationToken).ConfigureAwait(false)).PassUp<WorkspaceStoredMedia>();

        return Result<WorkspaceStoredMedia>.Succeeded(new WorkspaceStoredMedia(
            Guid.CreateVersion7(), plan.Record.Id, _settings.DocumentFileType, info.Length, hashing.Finish(),
            ConnectionPurposes.ByName("Documents").Name, info.Path, plan.Files.StoredUnder));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<long>> Record(WorkspaceDocumentUploadPlan plan, WorkspaceStoredMedia media, CancellationToken cancellationToken)
    {
        var organization = plan.Workspace.OrganizationId;
        var saved = await plan.Records.Records.Save(organization, plan.Record, plan.Revision, cancellationToken).ConfigureAwait(false);
        if (!saved.HasSucceeded(out var savedValue))
            return saved;

        plan.Progress.RecordSaved = true;
        WorkspaceDocumentLog<WorkspaceDocuments>.RecordSaved(_logger, plan.Workspace.Name, plan.Record.Id, savedValue);
        var added = await plan.Records.Media.Add(organization, media, savedValue, cancellationToken).ConfigureAwait(false);
        if (!added.HasSucceeded(out var addedValue))
            return added;

        WorkspaceDocumentLog<WorkspaceDocuments>.MediaAdded(_logger, plan.Workspace.Name, plan.Record.Id, addedValue);
        return await Link(plan, addedValue, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<long>> Link(WorkspaceDocumentUploadPlan plan, long revision, CancellationToken cancellationToken)
    {
        var current = revision;
        foreach (var link in plan.Links)
        {
            var added = await plan.Records.Links.Add(link.OrganizationId, link, current, cancellationToken).ConfigureAwait(false);
            if (!added.HasSucceeded(out var addedValue))
                return added;

            current = addedValue;
            WorkspaceDocumentLog<WorkspaceDocuments>.Linked(_logger, plan.Workspace.Name, link.DocumentId, link.TargetKind, link.TargetId, link.LinkKind, current);
        }

        return Result<long>.Succeeded(current);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Undo(WorkspaceDocumentUploadPlan plan, Result cause, CancellationToken cancellationToken)
    {
        var retracted = await Retract(plan, cancellationToken).ConfigureAwait(false);
        if (retracted.IsSuccess)
        {
            WorkspaceDocumentLog<WorkspaceDocuments>.UploadUndone(_logger, plan.Workspace.Name, plan.Record.Id);
            return cause;
        }

        if (retracted.IsCancelled)
            return retracted;

        var notUndone = WorkspaceDocumentLog<WorkspaceDocuments>.UploadNotUndone(
            _logger, plan.Workspace.Name, plan.Record.Id, cause.CurrentMessage ?? string.Empty, retracted.CurrentMessage ?? string.Empty);
        return Failure.From(new List<IGenericMessage>(cause.Messages) { notUndone });
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Retract(WorkspaceDocumentUploadPlan plan, CancellationToken cancellationToken)
    {
        var removed = await plan.Files.Execute(new DeleteCommand(plan.Path), cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess)
            return removed.PassUp();


        return plan.Progress.RecordSaved
            ? await Retire(plan.Records, plan.Record, cancellationToken).ConfigureAwait(false)
            : Result.Succeeded();
    }

    private WorkspaceDocumentItem Item(WorkspaceDocumentUploadPlan plan, WorkspaceStoredMedia media) =>
        new(
            plan.Record.Id, plan.Record.Title, media.Length, media.ContentHash, plan.Record.UploadedAt, plan.Workspace.Id, plan.Workspace.Name,
            [.. plan.Links.Where(link => string.Equals(link.LinkKind, _settings.SubjectLinkKind, StringComparison.OrdinalIgnoreCase)).Select(link => new WorkspaceDocumentSubject(link.TargetKind, link.TargetId))]);
}
