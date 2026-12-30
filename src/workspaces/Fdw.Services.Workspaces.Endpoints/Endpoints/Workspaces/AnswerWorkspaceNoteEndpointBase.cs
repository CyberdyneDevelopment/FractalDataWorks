using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Marks a question answered, or opens it again (FDW-8978).</summary>
/// <remarks>
/// Who may: the caller who may write the workspace, or the author of the question. Only a kind that states it can be answered is (a Question); a Comment or a Reply
/// is refused, from the kind's own property and never from its name. The note's body, subject and kind never change here: the write carries every other column
/// forward from the note as read.
/// </remarks>
public abstract class AnswerWorkspaceNoteEndpointBase : CrudUpdateEndpointBase<AnswerWorkspaceNoteRequest, WorkspaceNoteResponse>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly INoteConfigurationProvider _notes;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly WorkspaceNoteProjector _projector;
    private readonly IWorkspaceAccessPolicy _access;

    // Set by FindForUpdate, read by ValidateUpdate and Update -- all run within the same request, in that order, on a per-request endpoint instance.
    private IReadOnlyList<INoteImplementationConfiguration> _current = [];
    private INoteImplementationConfiguration? _note;

    /// <summary>Initializes a new instance of the <see cref="AnswerWorkspaceNoteEndpointBase"/> class.</summary>
    protected AnswerWorkspaceNoteEndpointBase(
        ILogger<AnswerWorkspaceNoteEndpointBase> logger,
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
    /// <remarks>The workspace's write standing, or being the question's author, decides; a platform permission alone does not.</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/notes/{Id}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Mark a question answered";

    /// <inheritdoc />
    protected override string EndpointDescription => "Marks a question answered, or opens it again. Only a question can be answered.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(AnswerWorkspaceNoteRequest request) => request.Id.ToString();

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceNoteResponse?>> FindForUpdate(AnswerWorkspaceNoteRequest request, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(request.Name, ct).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue)) return workspace.PassUp<WorkspaceNoteResponse?>();
        if (workspaceValue is null) return Result<WorkspaceNoteResponse?>.NoValue();

        var viewed = await _access.MayView(workspaceValue, ct).ConfigureAwait(false);
        if (viewed.IsCancelled) return viewed.PassUp<WorkspaceNoteResponse?>();
        if (viewed.IsFailure)
        {
            // Hidden answers as absent; an undetermined decision is passed on.
            return WorkspaceAccessRefusals.Hides(viewed)
                ? Result<WorkspaceNoteResponse?>.NoValue()
                : viewed.PassUp<WorkspaceNoteResponse?>();
        }

        // The note is read by its id, so a request for a note that is not there, is another workspace's or is not the caller's to answer costs one read and not a
        // read of every note in the store. Only this workspace's own current note counts: a note of another workspace is the same answer as none.
        var read = await _notes.Get(request.Id, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue)) return read.PassUp<WorkspaceNoteResponse?>();

        if (readValue is not { IsCurrent: true, IsDeleted: false } note || note.WorkspaceId != workspaceValue.Id)
            return Result<WorkspaceNoteResponse?>.NoValue();

        var permitted = await MayAnswer(request, workspaceValue, note, ct).ConfigureAwait(false);
        if (!permitted.IsSuccess) return permitted.PassUp<WorkspaceNoteResponse?>();

        // The replies the response shows are the notes that answer this one, and the provider has no read by parent or by workspace, so the whole store is read here
        // and filtered, once, after the caller is known to be permitted.
        var notes = await _notes.Get(ct).ConfigureAwait(false);
        if (!notes.HasSucceeded(out var notesValue)) return notes.PassUp<WorkspaceNoteResponse?>();

        if (notesValue is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger,
                ResultDetails.Create("name", request.Name));
        }

        _current = [.. notesValue.Where(n => n.WorkspaceId == workspaceValue.Id && n.IsCurrent && !n.IsDeleted)];
        _note = note;

        var projected = await _projector.One(workspaceValue.Name, _current, note, ct).ConfigureAwait(false);
        if (!projected.HasSucceeded(out var projectedValue)) return projected.PassUp<WorkspaceNoteResponse?>();

        return projectedValue is { } found
            ? Result<WorkspaceNoteResponse?>.Succeeded(found)
            : Result<WorkspaceNoteResponse?>.NoValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result> ValidateUpdate(AnswerWorkspaceNoteRequest request, WorkspaceNoteResponse existing, CancellationToken ct)
    {
        if (request.Answered is null)
        {
            return Task.FromResult<Result>(Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceNoteAnswerNotStated"), Logger,
                ResultDetails.Create("name", request.Name)));
        }

        var kind = WorkspaceNoteRules.Kind(request.Name, existing.NoteKind, Logger);
        if (!kind.HasSucceeded(out var kindValue)) return Task.FromResult(kind.PassUp());
        if (kindValue is not { } noteKind)
        {
            return Task.FromResult<Result>(Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger, ResultDetails.Create("name", request.Name)));
        }

        return Task.FromResult(WorkspaceNoteRules.Answerable(request.Name, existing.Id, noteKind, Logger));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceNoteResponse>> Update(
        AnswerWorkspaceNoteRequest request, WorkspaceNoteResponse existing, CancellationToken ct)
    {
        if (_note is not { } note)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceChildNotFound"), Logger,
                ResultDetails.Create("name", request.Name, "kind", "note", "id", request.Id));
        }

        if (_authContext.Current is not { } caller || !Guid.TryParse(caller.UserId, out var userId))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), Logger,
                ResultDetails.Create("name", request.Name, "reason", "the user who answers could not be resolved"));
        }

        // A question that already is what the request says is answered as it stands, with no write: marking an answered question answered again would replace who
        // answered it and when, and the record of the first answer would be lost.
        var answered = request.Answered.GetValueOrDefault();
        if (answered == note.IsAnswered)
            return await _projector.One(existing.WorkspaceName, _current, note, ct).ConfigureAwait(false);

        // The note is saved as a copy, never changed where it was read: the instance read may be one the provider holds, and a change made before the write would be
        // seen by every other request as the state of a write that may still be refused.
        var moved = Moved(note, answered, userId);
        var saved = await _notes.Update(moved, "Note", moved.Implementation, moved.Name, ct).ConfigureAwait(false);
        if (!saved.IsSuccess) return saved.PassUp<WorkspaceNoteResponse>();

        WorkspaceNoteLog<CrudUpdateEndpointBase<AnswerWorkspaceNoteRequest, WorkspaceNoteResponse>>.NoteAnswerChanged(Logger, request.Name, note.Id, answered, userId);
        return await _projector.One(existing.WorkspaceName, _current, moved, ct).ConfigureAwait(false);
    }

    // The note as read with only its answered state moved. Reopening clears who answered and when, so a question never carries the record of an answer it no longer has.
    private static NoteImplementationConfiguration Moved(INoteImplementationConfiguration note, bool answered, Guid userId) => new NoteImplementationConfiguration
    {
        Domain = note.Domain,
        Implementation = note.Implementation,
        Id = note.Id,
        Name = note.Name,
        SubjectType = note.SubjectType,
        SubjectId = note.SubjectId,
        WorkspaceId = note.WorkspaceId,
        Body = note.Body,
        AuthorUserId = note.AuthorUserId,
        NoteKind = note.NoteKind,
        ParentNoteId = note.ParentNoteId,
        IsAnswered = answered,
        AnsweredByUserId = answered ? userId : null,
        AnsweredAt = answered ? DateTimeOffset.UtcNow : null,
        TenantId = note.TenantId,
        VisibilityGroupId = note.VisibilityGroupId,
        IsCurrent = note.IsCurrent,
        IsDeleted = note.IsDeleted,
        SrcCreateDate = note.SrcCreateDate,
        CreateDate = note.CreateDate,
        CreateBy = note.CreateBy,
        CreateOnBehalfOf = note.CreateOnBehalfOf,
        ModifyDate = note.ModifyDate,
        ModifyBy = note.ModifyBy,
        ModifyOnBehalfOf = note.ModifyOnBehalfOf,
    };

    // The workspace's writer, or the note's author (who may view it, as this is only asked of a caller who does). A refusal that is only "not a writer"
    // falls back to authorship; an undetermined decision is passed up.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MayAnswer(
        AnswerWorkspaceNoteRequest request, IWorkspaceImplementationConfiguration workspace, INoteImplementationConfiguration note, CancellationToken ct)
    {
        var writes = await _access.MayWrite(workspace, ct).ConfigureAwait(false);
        if (writes.IsSuccess || writes.IsCancelled || WorkspaceAccessRefusals.IsUndetermined(writes)) return writes;

        return _authContext.Current is { } caller && Guid.TryParse(caller.UserId, out var userId) && userId == note.AuthorUserId
            ? Result.Succeeded()
            : Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceNoteAnswerNotPermitted"), Logger,
                ResultDetails.Create("name", request.Name, "noteId", request.Id));
    }
}
