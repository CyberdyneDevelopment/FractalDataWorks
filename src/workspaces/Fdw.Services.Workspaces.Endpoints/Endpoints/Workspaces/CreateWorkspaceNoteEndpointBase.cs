using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Fdw.Services.Users;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Writes a note inside a workspace.</summary>
/// <remarks>
/// Returns the created note in full rather than a bare id: the client appends it to the list
/// without refetching, and with only an id it would have to invent the timestamp and author name
/// to draw the row it just created — an invented row that would then differ from the one a refresh
/// shows.
/// <para>
/// A note states its kind (Comment, Question or Reply) and a subject kind a workspace can hold; a Reply names the note it answers, and that note is
/// a current one of this same workspace about the same subject (FDW-8978).
/// </para>
/// </remarks>
public abstract class CreateWorkspaceNoteEndpointBase : CrudCreateEndpointBase<CreateWorkspaceNoteRequest, WorkspaceNoteResponse>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly INoteConfigurationProvider _notes;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly WorkspaceNoteProjector _projector;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="CreateWorkspaceNoteEndpointBase"/> class the way 1.8.0 did, from the data set provider that labelled a data set subject (FDW-9147).</summary>
    /// <remarks>Labels the two kinds 1.8.0 labelled, a data set and a workspace, and no other. A host that registers label sources of its own uses the constructor that takes <see cref="IWorkspaceSubjectLabels"/>.</remarks>
    protected CreateWorkspaceNoteEndpointBase(
        ILogger<CreateWorkspaceNoteEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        INoteConfigurationProvider notes,
        IUserConfigurationProvider users,
        IAuthenticationContextAccessor authContext,
        IDataSetConfigurationProvider dataSets,
        IWorkspaceAccessPolicy access)
        : this(logger, workspaces, notes, users, authContext, ReleaseOneEightNoteSubjectLabels.Of(workspaces, dataSets), access)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CreateWorkspaceNoteEndpointBase"/> class.</summary>
    protected CreateWorkspaceNoteEndpointBase(
        ILogger<CreateWorkspaceNoteEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        INoteConfigurationProvider notes,
        IUserConfigurationProvider users,
        IAuthenticationContextAccessor authContext,
        IWorkspaceSubjectLabels labels,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _workspaces = workspaces;
        _notes = notes;
        _authContext = authContext;
        _projector = new WorkspaceNoteProjector(users, labels, logger);
        _access = access;
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>A note changes the workspace everyone in it reads, so <see cref="IWorkspaceAccessPolicy.MayWrite"/> decides: a Consumer, whose role is to read the project and not change it, cannot add one (FDW-936).</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/notes";

    /// <inheritdoc />
    protected override string EndpointSummary => "Write a note in a workspace";

    /// <inheritdoc />
    protected override string GetResourceName(CreateWorkspaceNoteRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<bool>> CheckExists(CreateWorkspaceNoteRequest request, CancellationToken ct)
        // Notes are not unique by anything -- two people may write the same sentence, and the same
        // person may write it twice. There is nothing here to collide with.
        => Task.FromResult(Result<bool>.Succeeded(false));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceNoteResponse>> Create(
        CreateWorkspaceNoteRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Body))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceNoteInvalid"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the note has no body"));
        }

        // The longest body is the host's configuration (Workspaces:Default:NoteMaxBodyLength, FDW-7104), enforced as a rejection rather than a truncation:
        // a silent truncation is unrecoverable, as the writer sees the note posted and not that the last sentence is gone. The column is varchar(MAX).
        var maxBodyLength = Resolve<WorkspaceLimits>().NoteMaxBodyLength;
        if (request.Body.Length > maxBodyLength)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceNoteInvalid"), Logger,
                ResultDetails.Create(
                    "name", request.Name,
                    "reason", $"the note is {request.Body.Length} characters and the limit is {maxBodyLength}"));
        }

        var kind = WorkspaceNoteRules.Kind(request.Name, request.Kind, Logger);
        if (!kind.HasSucceeded(out var kindValue)) return kind.PassUp<WorkspaceNoteResponse>();
        if (kindValue is not { } noteKind)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger, ResultDetails.Create("name", request.Name));
        }

        var subject = WorkspaceNoteSubjects.Validate(request.Name, request.SubjectKind, Logger);
        if (!subject.IsSuccess) return subject.PassUp<WorkspaceNoteResponse>();

        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (workspace.IsNone) return WorkspaceAccessRefusals.Absent<WorkspaceNoteResponse>(request.Name, Logger);
        if (!workspace.HasSucceeded(out var workspaceValue) || workspaceValue is null) return workspace.PassUp<WorkspaceNoteResponse>();

        var permitted = await _access.MayWrite(workspaceValue, ct).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted.PassUp<WorkspaceNoteResponse>();

        // The author comes from the token and the time from this clock. A client that could send
        // either could lie about both, and a note's value is that it records who saw what, when.
        if (_authContext.Current is not { } caller || !Guid.TryParse(caller.UserId, out var authorUserId))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the note's author could not be resolved"));
        }

        // The note this one answers is read by its id, and only when the request states one: a comment or a question reads no note at all. It counts only if it is a
        // current note of this workspace, so a note of another workspace is indistinguishable from none and the refusal says nothing about what another workspace holds.
        var parent = await ParentNote(workspaceValue.Id, request.ParentNoteId, ct).ConfigureAwait(false);
        if (!parent.HasSucceeded(out var parentValue)) return parent.PassUp<WorkspaceNoteResponse>();

        var parentRule = WorkspaceNoteRules.Parent(
            request.Name, noteKind, request.ParentNoteId, parentValue, request.SubjectKind, request.SubjectKey, Logger);
        if (!parentRule.IsSuccess) return parentRule.PassUp<WorkspaceNoteResponse>();

        var now = DateTimeOffset.UtcNow;
        var config = new NoteImplementationConfiguration
        {
            // Why CreateVersion7: the database mints no Id, and a time-ordered id keeps insert
            // order and sort order the same thing.
            Id = Guid.CreateVersion7(),
            // The implementation the Note domain provider is registered under; '' is registered for nothing.
            Implementation = "Note",
            // workspace.Note.Name is NOT NULL but a note has no name of its own -- it is the body.
            // The id is used rather than a slice of the body, which would look like a title and
            // become one.
            Name = Guid.CreateVersion7().ToString(),
            WorkspaceId = workspaceValue.Id,
            SubjectType = request.SubjectKind,
            SubjectId = request.SubjectKey,
            Body = request.Body,
            AuthorUserId = authorUserId,
            NoteKind = noteKind.Name,
            ParentNoteId = request.ParentNoteId,
            // Stated, not defaulted: a note starts unanswered, and the column has no default.
            IsAnswered = false,
            AnsweredByUserId = null,
            AnsweredAt = null,
            CreateDate = now,
        };

        var saved = await _notes.Create(config, "Note", config.Implementation, config.Name, ct).ConfigureAwait(false);
        if (!saved.IsSuccess) return saved.PassUp<WorkspaceNoteResponse>();

        WorkspaceNoteLog<CrudCreateEndpointBase<CreateWorkspaceNoteRequest, WorkspaceNoteResponse>>.NoteWritten(Logger, request.Name, noteKind.Name, config.Id, config.SubjectType, config.SubjectId);

        // Projected as the list projects it, so the row the client appends matches the one a refresh shows.
        return await _projector.One(workspaceValue.Name, [config], config, ct).ConfigureAwait(false);
    }

    // The note a reply answers: read by its id, and only when the request states one (a read of every note in the store is not made to find one). Success with no value
    // when no current note of this workspace has the id, whoever else holds it, so the caller's refusal is the same for a note that is not there and for one that is
    // another workspace's.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<INoteImplementationConfiguration?>> ParentNote(Guid workspaceId, Guid? parentNoteId, CancellationToken ct)
    {
        if (parentNoteId is not { } parentId)
            return Result<INoteImplementationConfiguration?>.NoValue();

        var read = await _notes.Get(parentId, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue)) return read.PassUp<INoteImplementationConfiguration?>();

        return readValue is { IsCurrent: true, IsDeleted: false } parent && parent.WorkspaceId == workspaceId
            ? Result<INoteImplementationConfiguration?>.Succeeded(parent)
            : Result<INoteImplementationConfiguration?>.NoValue();
    }
}
