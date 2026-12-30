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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WorkspaceDocumentItem>> Upload(
        IWorkspaceImplementationConfiguration workspace, WorkspaceDocumentUpload upload, CancellationToken cancellationToken = default)
    {
        var documentId = Guid.CreateVersion7();
        WorkspaceDocumentLog<WorkspaceDocuments>.UploadStarted(_logger, workspace.Name, documentId, upload.Length);
        var planned = await Plan(workspace, upload, documentId, cancellationToken).ConfigureAwait(false);
        if (!planned.HasSucceeded(out var plannedValue) || plannedValue is not { } plan)
            return planned.PassUp<WorkspaceDocumentItem>();

        var judged = await _judgement.Judge(plan, cancellationToken).ConfigureAwait(false);
        if (!judged.IsSuccess)
            return judged.PassUp<WorkspaceDocumentItem>();

        WorkspaceDocumentLog<WorkspaceDocuments>.UploadJudged(_logger, workspace.Name, documentId, _settings.DocumentType, plan.Links.Count);
        return await _writer.Write(plan, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<WorkspaceDocumentItem>>> List(
        IReadOnlyList<IWorkspaceImplementationConfiguration> workspaces, WorkspaceDocumentSubject? subject, CancellationToken cancellationToken = default)
    {
        var items = new List<WorkspaceDocumentItem>();
        foreach (var workspace in workspaces)
        {
            var listed = await ListOf(workspace, cancellationToken).ConfigureAwait(false);
            if (!listed.HasSucceeded(out var listedValue) || listedValue is not { } found)
                return listed;

            items.AddRange(found.Where(item => subject is null || Concerns(item, subject)));
        }

        WorkspaceDocumentLog<WorkspaceDocuments>.DocumentsRead(_logger, workspaces.Count, subject?.Kind ?? string.Empty, items.Count);
        return Result<IReadOnlyList<WorkspaceDocumentItem>>.Succeeded([.. items.OrderByDescending(item => item.UploadedAt).ThenBy(item => item.Id)]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> Count(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        var listed = await ListOf(workspace, cancellationToken).ConfigureAwait(false);
        return !listed.HasSucceeded(out var listedValue) || listedValue is not { } found
            ? listed.PassUp<int>()
            : Result<int>.Succeeded(found.Count);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WorkspaceDocumentContent>> Content(
        IWorkspaceImplementationConfiguration workspace, Guid documentId, DocumentRange? range, CancellationToken cancellationToken = default)
    {
        var found = await Find(workspace, documentId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } held)
            return found.PassUp<WorkspaceDocumentContent>();

        var read = range;
        if (read is not null && !held.Files.Capabilities.Contains(DocumentCapabilities.ByName("RangedReads")))
        {
            WorkspaceDocumentLog<WorkspaceDocuments>.RangeNotSupported(_logger, workspace.Name, documentId);
            read = null;
        }

        var content = await held.Files.Execute(new DownloadCommand(held.Media.Path, read), cancellationToken).ConfigureAwait(false);
        if (!content.HasSucceeded(out var contentValue) || contentValue is not { } opened)
            return content.PassUp<WorkspaceDocumentContent>();

        WorkspaceDocumentLog<WorkspaceDocuments>.ContentRead(_logger, workspace.Name, documentId, read is not null);
        return Result<WorkspaceDocumentContent>.Succeeded(new WorkspaceDocumentContent(held.Record.Title, held.Media.Length, read, opened));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(IWorkspaceImplementationConfiguration workspace, Guid documentId, CancellationToken cancellationToken = default)
    {
        var found = await Find(workspace, documentId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } held)
            return found.PassUp();

        // The file goes first: a delete answers the same when it is asked again (the store reports a missing file as false, not as a failure), so a record that could
        // not be retired after the file went is retired by asking again; the other order would leave a retired record over a file nobody lists.
        var removed = await held.Files.Execute(new DeleteCommand(held.Media.Path), cancellationToken).ConfigureAwait(false);
        if (!removed.IsSuccess)
            return removed.PassUp();

        var retired = await _writer.Retire(held.Records, held.Record, cancellationToken).ConfigureAwait(false);
        if (!retired.IsSuccess)
            return retired;

        WorkspaceDocumentLog<WorkspaceDocuments>.Deleted(_logger, workspace.Name, documentId);
        return Result.Succeeded();
    }

    private static bool Concerns(WorkspaceDocumentItem item, WorkspaceDocumentSubject subject) =>
        item.Subjects.Any(candidate => string.Equals(candidate.Kind, subject.Kind, StringComparison.OrdinalIgnoreCase) && candidate.Id == subject.Id);

    private static bool IsKind(string stated, string expected) => string.Equals(stated, expected, StringComparison.OrdinalIgnoreCase);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WorkspaceDocumentUploadPlan>> Plan(
        IWorkspaceImplementationConfiguration workspace, WorkspaceDocumentUpload upload, Guid documentId, CancellationToken cancellationToken)
    {
        var oversize = WorkspaceDocumentLimit.Check(_settings, upload.Length, workspace.Name, _logger);
        if (!oversize.IsSuccess)
            return oversize.PassUp<WorkspaceDocumentUploadPlan>();

        if (workspace.TenantId is not { } tenant)
        {
            return Failure.From(WorkspacesResultCodes.ByName("WorkspaceDocumentTenantUnknown"), _logger, ResultDetails.Create("name", workspace.Name));
        }

        var records = await _records.For(workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (!records.HasSucceeded(out var recordsValue) || recordsValue is not { } recordStore)
            return records.PassUp<WorkspaceDocumentUploadPlan>();

        var files = await _files.For(workspace.OrganizationId, ConnectionPurposes.ByName("Documents").Name, cancellationToken).ConfigureAwait(false);
        if (!files.HasSucceeded(out var filesValue) || filesValue is not { } fileStore)
            return files.PassUp<WorkspaceDocumentUploadPlan>();

        var revision = await recordStore.Revisions.Current(workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (!revision.HasSucceeded(out var revisionValue) || revisionValue is not { } current)
            return revision.PassUp<WorkspaceDocumentUploadPlan>();

        var path = DocumentPath.Parse(string.Concat("workspaces/", workspace.Id.ToString("D"), "/", documentId.ToString("D")), _logger);
        return !path.HasSucceeded(out var pathValue)
            ? path.PassUp<WorkspaceDocumentUploadPlan>()
            : Result<WorkspaceDocumentUploadPlan>.Succeeded(Assemble(workspace, upload, documentId, tenant, recordStore, fileStore, current.Revision, pathValue));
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

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<WorkspaceDocumentItem>>> ListOf(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken)
    {
        var records = await _records.For(workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (!records.HasSucceeded(out var recordsValue) || recordsValue is not { } store)
            return records.PassUp<IReadOnlyList<WorkspaceDocumentItem>>();

        var linked = await store.Links.To(workspace.OrganizationId, "Workspace", workspace.Id, cancellationToken).ConfigureAwait(false);
        if (!linked.HasSucceeded(out var linkedValue) || linkedValue is not { } links)
            return linked.PassUp<IReadOnlyList<WorkspaceDocumentItem>>();

        var documents = await store.Records.List(workspace.OrganizationId, _settings.DocumentType, cancellationToken).ConfigureAwait(false);
        if (!documents.HasSucceeded(out var documentsValue) || documentsValue is not { } all)
            return documents.PassUp<IReadOnlyList<WorkspaceDocumentItem>>();

        var ids = links.Where(link => IsKind(link.LinkKind, _settings.WorkspaceLinkKind)).Select(link => link.DocumentId).ToHashSet();
        var items = new List<WorkspaceDocumentItem>();
        foreach (var document in all.Where(candidate => ids.Contains(candidate.Id) && !IsKind(candidate.State, _settings.RemovedDocumentState)))
        {
            var item = await Item(store, workspace, document, cancellationToken).ConfigureAwait(false);
            if (!item.HasSucceeded(out var itemValue) || itemValue is not { } listed)
                return item.PassUp<IReadOnlyList<WorkspaceDocumentItem>>();

            items.Add(listed);
        }

        return Result<IReadOnlyList<WorkspaceDocumentItem>>.Succeeded(items);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WorkspaceDocumentItem>> Item(
        IDocumentRecordStore store, IWorkspaceImplementationConfiguration workspace, IDocumentRecord document, CancellationToken cancellationToken)
    {
        var media = await Media(store, document, cancellationToken).ConfigureAwait(false);
        if (!media.HasSucceeded(out var mediaValue) || mediaValue is not { } file)
            return media.PassUp<WorkspaceDocumentItem>();

        var from = await store.Links.From(document.OrganizationId, document.Id, cancellationToken).ConfigureAwait(false);
        if (!from.HasSucceeded(out var fromValue) || fromValue is not { } links)
            return from.PassUp<WorkspaceDocumentItem>();

        return Result<WorkspaceDocumentItem>.Succeeded(new WorkspaceDocumentItem(
            document.Id, document.Title, file.Length, file.ContentHash, document.UploadedAt, workspace.Id, workspace.Name,
            [.. links.Where(link => IsKind(link.LinkKind, _settings.SubjectLinkKind)).Select(link => new WorkspaceDocumentSubject(link.TargetKind, link.TargetId))]));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IStoredMedia>> Media(IDocumentRecordStore store, IDocumentRecord document, CancellationToken cancellationToken)
    {
        var listed = await store.Media.List(document.OrganizationId, document.Id, cancellationToken).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue) || listedValue is not { } rows)
            return listed.PassUp<IStoredMedia>();

        var original = rows.FirstOrDefault(row => IsKind(row.FileType, _settings.DocumentFileType));
        return original is null
            ? NotFound(document.OrganizationId, "StoredMedia", document.Id).PassUp<IStoredMedia>()
            : Result<IStoredMedia>.Succeeded(original);
    }

    // A document id the workspace does not hold answers as the layer's own not-found, whether the id is another workspace's, is retired or never existed: the caller cannot tell.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<HeldDocument>> Find(IWorkspaceImplementationConfiguration workspace, Guid documentId, CancellationToken cancellationToken)
    {
        var records = await _records.For(workspace.OrganizationId, cancellationToken).ConfigureAwait(false);
        if (!records.HasSucceeded(out var recordsValue) || recordsValue is not { } store)
            return records.PassUp<HeldDocument>();

        var linked = await store.Links.From(workspace.OrganizationId, documentId, cancellationToken).ConfigureAwait(false);
        if (!linked.HasSucceeded(out var linkedValue) || linkedValue is not { } links)
            return linked.PassUp<HeldDocument>();

        if (!links.Any(link => IsKind(link.LinkKind, _settings.WorkspaceLinkKind) && link.TargetId == workspace.Id))
            return NotFound(workspace.OrganizationId, "WorkspaceDocument", documentId).PassUp<HeldDocument>();

        return await Held(store, workspace, documentId, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<HeldDocument>> Held(
        IDocumentRecordStore store, IWorkspaceImplementationConfiguration workspace, Guid documentId, CancellationToken cancellationToken)
    {
        var record = await store.Records.Get(workspace.OrganizationId, documentId, cancellationToken).ConfigureAwait(false);
        if (!record.HasSucceeded(out var recordValue) || recordValue is not { } document)
            return record.PassUp<HeldDocument>();

        if (IsKind(document.State, _settings.RemovedDocumentState))
            return NotFound(workspace.OrganizationId, "WorkspaceDocument", documentId).PassUp<HeldDocument>();

        var media = await Media(store, document, cancellationToken).ConfigureAwait(false);
        if (!media.HasSucceeded(out var mediaValue) || mediaValue is not { } file)
            return media.PassUp<HeldDocument>();

        var files = await _files.Stored(workspace.OrganizationId, file.StoredUnder, cancellationToken).ConfigureAwait(false);
        return !files.HasSucceeded(out var filesValue) || filesValue is not { } fileStore

            ? files.PassUp<HeldDocument>()
            : Result<HeldDocument>.Succeeded(new HeldDocument(store, fileStore, document, file));
    }

    [ReturnsResultCodes(30451)]
    private Result NotFound(Guid organizationId, string entity, Guid id) =>
        Failure.From(
            DocumentRecordResultCodes.ByName("DocumentRecordNotFound"), _logger,
            ResultDetails.Create("OrganizationId", organizationId, "Entity", entity, "Id", id));

    private sealed record HeldDocument(IDocumentRecordStore Records, IDocumentStore Files, IDocumentRecord Record, IStoredMedia Media);
}
