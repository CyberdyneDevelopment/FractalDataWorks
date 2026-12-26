using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Abstractions;
using Fdw.Documents.Abstractions.Capabilities;
using Fdw.Documents.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions.Definitions;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// An organization's two document stores held in memory (FDW-8981): a file store that keeps bytes by path and a document record store that keeps records, media rows and
/// links, with the organization's revision checked on every write as the real store checks it. They record what was written, in order, so a scenario can read it back.
/// </summary>
internal sealed class WorkspaceDocumentsRig
{
    public static readonly Guid TenantId = Guid.CreateVersion7();
    public static readonly Guid OrganizationId = Guid.CreateVersion7();

    public WorkspaceDocumentsRig()
    {
        Files = new InMemoryFiles();
        Records = new InMemoryRecords(State, Written);
        Media = new InMemoryMedia(State, Written);
        Links = new InMemoryLinks(State, Written);
        DocumentTypes = new InMemoryDefinitions<IDocumentTypeDefinition>
        {
            Items = [new TypeDefinition("WorkspaceDocument")],
        };
        Stages = new InMemoryDefinitions<IWorkflowStageDefinition>
        {
            Items =
            [
                new StageDefinition("WorkspaceDocumentActive", "WorkspaceDocument", 1),
                new StageDefinition("WorkspaceDocumentRemoved", "WorkspaceDocument", 2),
            ],
        };
        LinkKinds = new InMemoryDefinitions<ILinkKindDefinition>
        {
            Items = [new LinkKindDefinition("BelongsToWorkspace"), new LinkKindDefinition("AboutSubject")],
        };
    }

    /// <summary>Gets the organization's revision, which every write checks and bumps.</summary>
    public OrganizationState State { get; } = new();

    /// <summary>Gets what was written to the record store, in order, as "Save", "Media" or "Link" with the revision each was given and each returned.</summary>
    public List<string> Written { get; } = [];

    public InMemoryFiles Files { get; }

    public InMemoryRecords Records { get; }

    public InMemoryMedia Media { get; }

    public InMemoryLinks Links { get; }

    public InMemoryDefinitions<IDocumentTypeDefinition> DocumentTypes { get; }

    public InMemoryDefinitions<IWorkflowStageDefinition> Stages { get; }

    public InMemoryDefinitions<ILinkKindDefinition> LinkKinds { get; }

    /// <summary>Gets or sets the target kinds and targets the links may point at; the workspace and a data set by default.</summary>
    public InMemoryTargets Targets { get; } = new();

    /// <summary>Gets or sets whether the organization has a file store assigned; when false, finding one fails with the store's own refusal.</summary>
    public bool FilesAssigned { get; set; } = true;

    /// <summary>Gets or sets whether the organization has a document records store assigned; when false, finding one fails with the store's own refusal.</summary>
    public bool RecordsAssigned { get; set; } = true;

    /// <summary>Gets the stores as the services that find them answer.</summary>
    /// <returns>The document record stores and the file stores.</returns>
    public (IDocumentRecordStores Records, IDocumentStores Files) Stores()
    {
        var store = new Mock<IDocumentRecordStore>();
        store.SetupGet(s => s.Records).Returns(Records);
        store.SetupGet(s => s.Media).Returns(Media);
        store.SetupGet(s => s.Links).Returns(Links);
        store.SetupGet(s => s.Revisions).Returns(new InMemoryRevisions(State));
        store.SetupGet(s => s.Targets).Returns(Targets);
        store.SetupGet(s => s.DocumentTypes).Returns(DocumentTypes);
        store.SetupGet(s => s.WorkflowStages).Returns(Stages);
        store.SetupGet(s => s.LinkKinds).Returns(LinkKinds);

        var records = new Mock<IDocumentRecordStores>();
        records.Setup(r => r.For(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => RecordsAssigned
                ? GenericResult<IDocumentRecordStore>.Success(store.Object)
                : GenericResult.Failure(DocumentRecordResultCodes.ByName("DocumentRecordNotFound"), ResultDetails.Create("OrganizationId", OrganizationId, "Entity", "assignment", "Id", Guid.Empty))
                    .ToNewResult<IDocumentRecordStore>());

        var files = new Mock<IDocumentStores>();
        files.Setup(f => f.For(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => FilesAssigned
                ? GenericResult<IDocumentStore>.Success(Files)
                : GenericResult.Failure(DocumentRecordResultCodes.ByName("DocumentRecordNotFound"), ResultDetails.Create("OrganizationId", OrganizationId, "Entity", "assignment", "Id", Guid.Empty))
                    .ToNewResult<IDocumentStore>());
        files.Setup(f => f.Stored(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IDocumentStore>.Success(Files));
        return (records.Object, files.Object);
    }

    /// <summary>Gets the clock the service stamps uploads with: each reading is a minute after the one before, so uploads have a known order.</summary>
    public SteppingClock Clock { get; } = new();

    /// <summary>Builds the service over the stores, with the settings the option declares unless a scenario states others.</summary>
    /// <param name="maxBytes">The largest file in bytes; 0 for none.</param>
    /// <returns>The service.</returns>
    public WorkspaceDocuments Service(long maxBytes = 0)
    {
        var (records, files) = Stores();
        return new WorkspaceDocuments(
            records, files,
            new WorkspaceDocumentSettings("WorkspaceDocument", "WorkspaceDocumentActive", "WorkspaceDocumentRemoved", "BelongsToWorkspace", "AboutSubject", "Original", maxBytes),
            Clock,
            NullLogger<WorkspaceDocuments>.Instance);
    }

    /// <summary>The organization's revision.</summary>
    internal sealed class SteppingClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now = _now.AddMinutes(1);
    }

    internal sealed class OrganizationState
    {
        public long Revision { get; set; }
    }

    internal sealed class InMemoryFiles : IDocumentStore
    {
        public Dictionary<string, byte[]> Stored { get; } = new(StringComparer.Ordinal);

        public List<string> Deleted { get; } = [];

        public DocumentScope Scope { get; } = new(DocumentPath.Root);

        public Guid StoredUnder { get; } = Guid.CreateVersion7();

        public IReadOnlyCollection<IDocumentCapability> Capabilities { get; set; } = [];

        public async Task<IGenericResult<T>> Execute<T>(IDocumentCommand<T> command, CancellationToken cancellationToken = default)
        {
            switch (command)
            {
                case UploadCommand upload:
                    using (var buffer = new MemoryStream())
                    {
                        await upload.Content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
                        Stored[upload.Path.Value] = buffer.ToArray();
                        return (IGenericResult<T>)(object)GenericResult<DocumentInfo>.Success(
                            new DocumentInfo(upload.Path, buffer.Length, upload.ContentType, DateTimeOffset.UnixEpoch, null, null, upload.Metadata));
                    }

                case DownloadCommand download:
                    var bytes = Stored[download.Path.Value];
                    var slice = download.Range is { } range ? bytes.Skip((int)range.Offset).Take((int)range.Length).ToArray() : bytes;
                    var info = new DocumentInfo(download.Path, bytes.Length, "application/pdf", DateTimeOffset.UnixEpoch, null, null, new Dictionary<string, string>());
                    return (IGenericResult<T>)(object)GenericResult<DocumentContent>.Success(new DocumentContent(info, new MemoryStream(slice)));

                case DeleteCommand delete:
                    Deleted.Add(delete.Path.Value);
                    return (IGenericResult<T>)(object)GenericResult<bool>.Success(Stored.Remove(delete.Path.Value));

                default:
                    throw new InvalidOperationException("The in-memory file store was given a command it does not know: " + command.GetType().Name);
            }
        }
    }

    internal sealed class InMemoryRecords(OrganizationState state, List<string> written) : IDocumentRecords
    {
        public Dictionary<Guid, IDocumentRecord> Rows { get; } = [];

        /// <summary>Gets how many saves were attempted, so a scenario can show that a conflict was not retried.</summary>
        public int Attempts { get; private set; }

        /// <summary>Gets or sets what another writer does between the revision being read and the save being made.</summary>
        public Action? BeforeSave { get; set; }

        public Task<IGenericResult<IDocumentRecord>> Get(Guid organizationId, Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.TryGetValue(id, out var found)
                ? GenericResult<IDocumentRecord>.Success(found)
                : NotFound(organizationId, id).ToNewResult<IDocumentRecord>());

        public Task<IGenericResult<IReadOnlyList<IDocumentRecord>>> List(Guid organizationId, string documentType, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<IReadOnlyList<IDocumentRecord>>.Success([.. Rows.Values.Where(row => string.Equals(row.DocumentType, documentType, StringComparison.OrdinalIgnoreCase))]));

        public Task<IGenericResult<long>> Save(Guid organizationId, IDocumentRecord document, long expectedRevision, CancellationToken cancellationToken = default)
        {
            Attempts++;
            BeforeSave?.Invoke();
            if (expectedRevision != state.Revision)
                return Task.FromResult(Conflict(organizationId, state.Revision, expectedRevision));

            Rows[document.Id] = document;
            written.Add(string.Concat("Save ", document.State, " at ", expectedRevision));
            return Task.FromResult(GenericResult<long>.Success(++state.Revision));
        }
    }

    internal sealed class InMemoryMedia(OrganizationState state, List<string> written) : IDocumentMedia
    {
        public List<IStoredMedia> Rows { get; } = [];

        public Task<IGenericResult<IReadOnlyList<IStoredMedia>>> List(Guid organizationId, Guid documentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<IReadOnlyList<IStoredMedia>>.Success([.. Rows.Where(row => row.DocumentId == documentId)]));

        public Task<IGenericResult<long>> Add(Guid organizationId, IStoredMedia media, long expectedRevision, CancellationToken cancellationToken = default)
        {
            if (expectedRevision != state.Revision)
                return Task.FromResult(Conflict(organizationId, state.Revision, expectedRevision));

            Rows.Add(media);
            written.Add("Media at " + expectedRevision);
            return Task.FromResult(GenericResult<long>.Success(++state.Revision));
        }
    }

    /// <summary>The links, refused as the real store refuses them: by the first problem of the command it would send.</summary>
    internal sealed class InMemoryLinks(OrganizationState state, List<string> written) : IDocumentLinks
    {
        public List<IDocumentLink> Rows { get; } = [];

        public Task<IGenericResult<IReadOnlyList<IDocumentLink>>> From(Guid organizationId, Guid documentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ListLinksFromCommand(organizationId, documentId).FirstProblem() is { } problem
                ? Refused<IReadOnlyList<IDocumentLink>>("ListLinksFrom", problem)
                : GenericResult<IReadOnlyList<IDocumentLink>>.Success([.. Rows.Where(row => row.DocumentId == documentId)]));

        public Task<IGenericResult<IReadOnlyList<IDocumentLink>>> To(Guid organizationId, string targetKind, Guid targetId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ListLinksToCommand(organizationId, targetKind, targetId).FirstProblem() is { } problem
                ? Refused<IReadOnlyList<IDocumentLink>>("ListLinksTo", problem)
                : GenericResult<IReadOnlyList<IDocumentLink>>.Success(
                    [.. Rows.Where(row => string.Equals(row.TargetKind, targetKind, StringComparison.OrdinalIgnoreCase) && row.TargetId == targetId)]));

        public Task<IGenericResult<long>> Add(Guid organizationId, IDocumentLink link, long expectedRevision, CancellationToken cancellationToken = default)
        {
            if (new AddDocumentLinkCommand(organizationId, link, expectedRevision).FirstProblem() is { } problem)
                return Task.FromResult(Refused<long>("AddDocumentLink", problem));

            if (expectedRevision != state.Revision)
                return Task.FromResult(Conflict(organizationId, state.Revision, expectedRevision));

            Rows.Add(link);
            written.Add(string.Concat("Link ", link.LinkKind, " at ", expectedRevision));
            return Task.FromResult(GenericResult<long>.Success(++state.Revision));
        }

        public Task<IGenericResult<long>> Remove(Guid organizationId, Guid id, long expectedRevision, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("A workspace document never removes a link.");
    }

    internal sealed class InMemoryRevisions(OrganizationState state) : IOrganizationRevisions
    {
        public Task<IGenericResult<IOrganizationRevision>> Current(Guid organizationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<IOrganizationRevision>.Success(new StoredRevision(organizationId, state.Revision)));

        public Task<IGenericResult<IOrganizationRevision>> Start(Guid organizationId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Nothing starts an organization's records but the operator.");
    }

    internal sealed class InMemoryTargets : ILinkTargets
    {
        public HashSet<(string Kind, Guid Id)> Known { get; } = [];

        public Task<IGenericResult<IReadOnlyList<string>>> Kinds(Guid organizationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<IReadOnlyList<string>>.Success(["Workspace", "DataSet"]));

        public Task<IGenericResult<bool>> Exists(Guid organizationId, string targetKind, Guid targetId, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<bool>.Success(Known.Contains((targetKind, targetId))));
    }

    internal sealed class InMemoryDefinitions<T> : IDocumentDefinitions<T>
        where T : IScopedDefinition
    {
        public List<T> Items { get; set; } = [];

        public Task<IGenericResult<IReadOnlyList<T>>> Rows(Guid tenantId, Guid? organizationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<IReadOnlyList<T>>.Success([.. Items]));

        // The workspace document service never saves or removes a definition; these keep the double whole, replacing by id and refusing an id the level does not hold.
        public Task<IGenericResult> Save(T definition, CancellationToken cancellationToken = default)
        {
            Items.RemoveAll(item => item.Id == definition.Id);
            Items.Add(definition);
            return Task.FromResult(GenericResult.Success());
        }

        public Task<IGenericResult> Remove(Guid tenantId, Guid? organizationId, Guid definitionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.RemoveAll(item => item.Id == definitionId && item.TenantId == tenantId && item.OrganizationId == organizationId) > 0
                ? GenericResult.Success()
                : GenericResult.Failure(
                    DocumentRecordResultCodes.ByName("DocumentDefinitionNotFound"),
                    ResultDetails.Create("Kind", typeof(T).Name, "DefinitionId", definitionId, "TenantId", tenantId)));
    }

    private static IGenericResult<T> Refused<T>(string command, string reason) =>
        GenericResult.Failure(
                DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"),
                ResultDetails.Create("Command", command, "Reason", reason, "OrganizationId", OrganizationId))
            .ToNewResult<T>();

    private static IGenericResult NotFound(Guid organizationId, Guid id) =>
        GenericResult.Failure(DocumentRecordResultCodes.ByName("DocumentRecordNotFound"), ResultDetails.Create("OrganizationId", organizationId, "Entity", "DocumentRecord", "Id", id));

    private static IGenericResult<long> Conflict(Guid organizationId, long current, long expected) =>
        GenericResult.Failure(
                DocumentRecordResultCodes.ByName("DocumentRevisionConflict"),
                ResultDetails.Create("OrganizationId", organizationId, "Current", current, "Expected", expected))
            .ToNewResult<long>();

    private sealed record StoredRevision(Guid OrganizationId, long Revision) : IOrganizationRevision;

    private sealed record TypeDefinition(string Code) : IDocumentTypeDefinition
    {
        public Guid Id { get; } = Guid.CreateVersion7();

        public Guid? TenantId => null;

        public Guid? OrganizationId => null;

        public bool Locked => false;

        public string Name => Code;

        public string? Description => null;

        public IReadOnlyList<IDocumentTypeAttribute> Attributes => [];

        public string? Workflow => null;

        public IDefinitionPrincipal? Custodian => null;

        public string? Classification => null;

        public int? HideAfterRecordedDays => null;

        public int? PurgeAfterHiddenDays => null;

        public IReadOnlyList<IDocumentTypeCopyRule> CopyRules => [];

        public string? SettingsJson => null;
    }

    private sealed record StageDefinition(string Code, string DocumentType, int Order) : IWorkflowStageDefinition
    {
        public Guid Id { get; } = Guid.CreateVersion7();

        public Guid? TenantId => null;

        public Guid? OrganizationId => null;

        public bool Locked => false;

        public string Name => Code;

        public string? Workflow => null;

        public int? DaysAllowed => null;

        public IDefinitionPrincipal? ApprovedBy => null;

        public string? Marks => null;
    }

    private sealed record LinkKindDefinition(string Code) : ILinkKindDefinition
    {
        public Guid Id { get; } = Guid.CreateVersion7();

        public Guid? TenantId => null;

        public Guid? OrganizationId => null;

        public bool Locked => false;

        public string Name => Code;
    }
}
