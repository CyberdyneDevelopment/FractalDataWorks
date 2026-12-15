using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Abstractions;
using Fdw.Documents.Abstractions.Capabilities;
using Fdw.Documents.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Purposes;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The documents of a workspace (FDW-8981): the bytes in the organization's file store, the record, media row and links in its document record layer.
/// </summary>
/// <remarks>
/// The service finds the organization's two stores through <see cref="IDocumentRecordStores"/> and <see cref="IDocumentStores"/> and writes through them; it never picks a
/// store itself, so an organization with no assignment is refused with the store's own coded failure. It does not judge who the caller is: the endpoint asks
/// <see cref="IWorkspaceAccessPolicy"/> first. Every write reads the organization's revision just before and passes a conflict up; nothing is retried.
/// </remarks>
public sealed class WorkspaceDocuments : IWorkspaceDocuments
{
    private readonly IDocumentRecordStores _records;
    private readonly IDocumentStores _files;
    private readonly WorkspaceDocumentSettings _settings;
    private readonly TimeProvider _time;
    private readonly ILogger<WorkspaceDocuments> _logger;
    private readonly WorkspaceDocumentWriter _writer;
    private readonly WorkspaceDocumentJudgement _judgement;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceDocuments"/> class.</summary>
    /// <param name="records">Finds an organization's document record store.</param>
    /// <param name="files">Finds an organization's file store.</param>
    /// <param name="settings">The definition names and the size limit, from the option.</param>
    /// <param name="time">The clock a document's upload time is read from.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceDocuments(
        IDocumentRecordStores records,
        IDocumentStores files,
        WorkspaceDocumentSettings settings,
        TimeProvider time,
        ILogger<WorkspaceDocuments>? logger = null)
    {
        _records = records;
        _files = files;
        _settings = settings;
        _time = time;
        _logger = logger ?? NullLogger<WorkspaceDocuments>.Instance;
        _writer = new WorkspaceDocumentWriter(settings, _logger);
        _judgement = new WorkspaceDocumentJudgement(settings, _logger);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<WorkspaceDocumentItem>> Upload(
        IWorkspaceImplementationConfiguration workspace, WorkspaceDocumentUpload upload, CancellationToken cancellationToken = default)
    {
        var documentId = Guid.CreateVersion7();
        WorkspaceDocumentLog.UploadStarted(_logger, workspace.Name, documentId, upload.Length);
        var planned = await Plan(workspace, upload, documentId, cancellationToken).ConfigureAwait(false);
        if (planned.IsFailure || planned.Value is not { } plan)
            return planned.ToNewResult<WorkspaceDocumentItem>();

        var judged = await _judgement.Judge(plan, cancellationToken).ConfigureAwait(false);
        if (judged.IsFailure)
            return judged.ToNewResult<WorkspaceDocumentItem>();

        WorkspaceDocumentLog.UploadJudged(_logger, workspace.Name, documentId, _settings.DocumentType, plan.Links.Count);
        return await _writer.Write(plan, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<WorkspaceDocumentItem>>> List(
        IReadOnlyList<IWorkspaceImplementationConfiguration> workspaces, WorkspaceDocumentSubject? subject, CancellationToken cancellationToken = default)
    {
        var items = new List<WorkspaceDocumentItem>();
        foreach (var workspace in workspaces)
        {
            var listed = await ListOf(workspace, cancellationToken).ConfigureAwait(false);
            if (listed.IsFailure || listed.Value is not { } found)
                return listed;

            items.AddRange(found.Where(item => subject is null || Concerns(item, subject)));
        }

        WorkspaceDocumentLog.DocumentsRead(_logger, workspaces.Count, subject?.Kind ?? string.Empty, items.Count);
        return GenericResult<IReadOnlyList<WorkspaceDocumentItem>>.Success([.. items.OrderByDescending(item => item.UploadedAt).ThenBy(item => item.Id)]);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<int>> Count(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        var listed = await ListOf(workspace, cancellationToken).ConfigureAwait(false);
        return listed.IsFailure || listed.Value is not { } found
            ? listed.ToNewResult<int>()
            : GenericResult<int>.Success(found.Count);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<WorkspaceDocumentContent>> Content(
        IWorkspaceImplementationConfiguration workspace, Guid documentId, DocumentRange? range, CancellationToken cancellationToken = default)
    {
        var found = await Find(workspace, documentId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure || found.Value is not { } held)
            return found.ToNewResult<WorkspaceDocumentContent>();

        var read = range;
        if (read is not null && !held.Files.Capabilities.Contains(DocumentCapabilities.ByName("RangedReads")))
        {
            WorkspaceDocumentLog.RangeNotSupported(_logger, workspace.Name, documentId);
            read = null;
        }

        var content = await held.Files.Execute(new DownloadCommand(held.Media.Path, read), cancellationToken).ConfigureAwait(false);
        if (content.IsFailure || content.Value is not { } opened)
            return content.ToNewResult<WorkspaceDocumentContent>();

        WorkspaceDocumentLog.ContentRead(_logger, workspace.Name, documentId, read is not null);
        return GenericResult<WorkspaceDocumentContent>.Success(new WorkspaceDocumentContent(held.Record.Title, held.Media.Length, read, opened));
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Delete(IWorkspaceImplementationConfiguration workspace, Guid documentId, CancellationToken cancellationToken = default)
    {
        var found = await Find(workspace, documentId, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure || found.Value is not { } held)
            return found;

        // The file goes first: a delete answers the same when it is asked again (the store reports a missing file as false, not as a failure), so a record that could
        // not be retired after the file went is retired by asking again; the other order would leave a retired record over a file nobody lists.
        var removed = await held.Files.Execute(new DeleteCommand(held.Media.Path), cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
            return removed;

        var retired = await _writer.Retire(held.Records, held.Record, cancellationToken).ConfigureAwait(false);
        if (retired.IsFailure)
            return retired;

        WorkspaceDocumentLog.Deleted(_logger, workspace.Name, documentId);
        return GenericResult.Success();
    }

    private static bool Concerns(WorkspaceDocumentItem item, WorkspaceDocumentSubject subject) =>
        item.Subjects.Any(candidate => string.Equals(candidate.Kind, subject.Kind, StringComparison.OrdinalIgnoreCase) && candidate.Id == subject.Id);

    private static bool IsKind(string stated, string expected) => string.Equals(stated, expected, StringComparison.OrdinalIgnoreCase);

    private async Task<IGenericResult<WorkspaceDocumentUploadPlan>> Plan(
        IWorkspaceImplementationConfiguration workspace, WorkspaceDocumentUpload upload, Guid documentId, CancellationToken cancellationToken)
    {
        var oversize = WorkspaceDocumentLimit.Check(_settings, upload.Length, workspace.Name, _logger);
        if (oversize.IsFailure)
            return oversize.ToNewResult<WorkspaceDocumentUploadPlan>();

        if (workspace.TenantId is not { } tenant)
        {
            return GenericResult.Failure(WorkspacesResultCodes.ByName("WorkspaceDocumentTenantUnknown"), _logger, ResultDetails.Create("name", workspace.Name))
                .ToNewResult<WorkspaceDocumentUploadPlan>();
        }

        var records = await _records.For(workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (records.IsFailure || records.Value is not { } recordStore)
            return records.ToNewResult<WorkspaceDocumentUploadPlan>();

        var files = await _files.For(workspace.OrganizationId, ConnectionPurposes.ByName("Documents").Name, cancellationToken).ConfigureAwait(false);
        if (files.IsFailure || files.Value is not { } fileStore)
            return files.ToNewResult<WorkspaceDocumentUploadPlan>();

        var revision = await recordStore.Revisions.Current(workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (revision.IsFailure || revision.Value is not { } current)
            return revision.ToNewResult<WorkspaceDocumentUploadPlan>();

        var path = DocumentPath.Parse(string.Concat("workspaces/", workspace.Id.ToString("D"), "/", documentId.ToString("D")), _logger);
        return path.IsFailure
            ? path.ToNewResult<WorkspaceDocumentUploadPlan>()
            : GenericResult<WorkspaceDocumentUploadPlan>.Success(Assemble(workspace, upload, documentId, tenant, recordStore, fileStore, current.Revision, path.Value));
    }

    private WorkspaceDocumentUploadPlan Assemble(
        IWorkspaceImplementationConfiguration workspace, WorkspaceDocumentUpload upload, Guid documentId, Guid tenant,
        IDocumentRecordStore records, IDocumentStore files, long revision, DocumentPath path)
    {
        var organization = workspace.OrganizationId;
        var links = new List<WorkspaceDocumentLink>
        {
            new(Guid.CreateVersion7(), organization, documentId, _settings.WorkspaceLinkKind, "Workspace", workspace.Id),
        };
        if (upload.Subject is { } subject)
            links.Add(new(Guid.CreateVersion7(), organization, documentId, _settings.SubjectLinkKind, subject.Kind, subject.Id));

        var record = new WorkspaceDocumentRecord(
            documentId, organization, _settings.DocumentType, upload.Title, _settings.DocumentState, null, _time.GetUtcNow(), null);
        return new WorkspaceDocumentUploadPlan(workspace, upload, tenant, records, files, revision, record, path, links, new UploadProgress());
    }

    private async Task<IGenericResult<IReadOnlyList<WorkspaceDocumentItem>>> ListOf(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken)
    {
        var records = await _records.For(workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (records.IsFailure || records.Value is not { } store)
            return records.ToNewResult<IReadOnlyList<WorkspaceDocumentItem>>();

        var linked = await store.Links.To(workspace.OrganizationId, "Workspace", workspace.Id, cancellationToken).ConfigureAwait(false);
        if (linked.IsFailure || linked.Value is not { } links)
            return linked.ToNewResult<IReadOnlyList<WorkspaceDocumentItem>>();

        var documents = await store.Records.List(workspace.OrganizationId, _settings.DocumentType, cancellationToken).ConfigureAwait(false);
        if (documents.IsFailure || documents.Value is not { } all)
            return documents.ToNewResult<IReadOnlyList<WorkspaceDocumentItem>>();

        var ids = links.Where(link => IsKind(link.LinkKind, _settings.WorkspaceLinkKind)).Select(link => link.DocumentId).ToHashSet();
        var items = new List<WorkspaceDocumentItem>();
        foreach (var document in all.Where(candidate => ids.Contains(candidate.Id) && !IsKind(candidate.State, _settings.RemovedDocumentState)))
        {
            var item = await Item(store, workspace, document, cancellationToken).ConfigureAwait(false);
            if (item.IsFailure || item.Value is not { } listed)
                return item.ToNewResult<IReadOnlyList<WorkspaceDocumentItem>>();

            items.Add(listed);
        }

        return GenericResult<IReadOnlyList<WorkspaceDocumentItem>>.Success(items);
    }

    private async Task<IGenericResult<WorkspaceDocumentItem>> Item(
        IDocumentRecordStore store, IWorkspaceImplementationConfiguration workspace, IDocumentRecord document, CancellationToken cancellationToken)
    {
        var media = await Media(store, document, cancellationToken).ConfigureAwait(false);
        if (media.IsFailure || media.Value is not { } file)
            return media.ToNewResult<WorkspaceDocumentItem>();

        var from = await store.Links.From(document.OrganizationId, document.Id, cancellationToken).ConfigureAwait(false);
        if (from.IsFailure || from.Value is not { } links)
            return from.ToNewResult<WorkspaceDocumentItem>();

        return GenericResult<WorkspaceDocumentItem>.Success(new WorkspaceDocumentItem(
            document.Id, document.Title, file.Length, file.ContentHash, document.UploadedAt, workspace.Id, workspace.Name,
            [.. links.Where(link => IsKind(link.LinkKind, _settings.SubjectLinkKind)).Select(link => new WorkspaceDocumentSubject(link.TargetKind, link.TargetId))]));
    }

    private async Task<IGenericResult<IStoredMedia>> Media(IDocumentRecordStore store, IDocumentRecord document, CancellationToken cancellationToken)
    {
        var listed = await store.Media.List(document.OrganizationId, document.Id, cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure || listed.Value is not { } rows)
            return listed.ToNewResult<IStoredMedia>();

        var original = rows.FirstOrDefault(row => IsKind(row.FileType, _settings.DocumentFileType));
        return original is null
            ? NotFound(document.OrganizationId, "StoredMedia", document.Id).ToNewResult<IStoredMedia>()
            : GenericResult<IStoredMedia>.Success(original);
    }

    // A document id the workspace does not hold answers as the layer's own not-found, whether the id is another workspace's, is retired or never existed: the caller cannot tell.
    private async Task<IGenericResult<HeldDocument>> Find(IWorkspaceImplementationConfiguration workspace, Guid documentId, CancellationToken cancellationToken)
    {
        var records = await _records.For(workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (records.IsFailure || records.Value is not { } store)
            return records.ToNewResult<HeldDocument>();

        var linked = await store.Links.From(workspace.OrganizationId, documentId, cancellationToken).ConfigureAwait(false);
        if (linked.IsFailure || linked.Value is not { } links)
            return linked.ToNewResult<HeldDocument>();

        if (!links.Any(link => IsKind(link.LinkKind, _settings.WorkspaceLinkKind) && link.TargetId == workspace.Id))
            return NotFound(workspace.OrganizationId, "WorkspaceDocument", documentId).ToNewResult<HeldDocument>();

        return await Held(store, workspace, documentId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<HeldDocument>> Held(
        IDocumentRecordStore store, IWorkspaceImplementationConfiguration workspace, Guid documentId, CancellationToken cancellationToken)
    {
        var record = await store.Records.Get(workspace.OrganizationId, documentId, cancellationToken).ConfigureAwait(false);
        if (record.IsFailure || record.Value is not { } document)
            return record.ToNewResult<HeldDocument>();

        if (IsKind(document.State, _settings.RemovedDocumentState))
            return NotFound(workspace.OrganizationId, "WorkspaceDocument", documentId).ToNewResult<HeldDocument>();

        var media = await Media(store, document, cancellationToken).ConfigureAwait(false);
        if (media.IsFailure || media.Value is not { } file)
            return media.ToNewResult<HeldDocument>();

        var files = await _files.Stored(workspace.OrganizationId, file.StoredUnder, cancellationToken).ConfigureAwait(false);
        return files.IsFailure || files.Value is not { } fileStore
            ? files.ToNewResult<HeldDocument>()
            : GenericResult<HeldDocument>.Success(new HeldDocument(store, fileStore, document, file));
    }

    private IGenericResult NotFound(Guid organizationId, string entity, Guid id) =>
        GenericResult.Failure(
            DocumentRecordResultCodes.ByName("DocumentRecordNotFound"), _logger,
            ResultDetails.Create("OrganizationId", organizationId, "Entity", entity, "Id", id));

    private sealed record HeldDocument(IDocumentRecordStore Records, IDocumentStore Files, IDocumentRecord Record, IStoredMedia Media);
}
