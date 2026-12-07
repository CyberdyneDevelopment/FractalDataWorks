using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists the discussion raised inside one workspace: comments and questions, each with the replies that answer it, newest first.</summary>
/// <remarks>
/// Scoped to the workspace the note was RAISED IN, which is what workspace.Note.WorkspaceId records.
/// A data set sitting in three workspaces does not scatter its notes across all three. A thing that was PROMOTED is different: its discussion stays where it was
/// raised, so a read that states a subject (<c>subjectKind</c> and <c>subjectId</c>) answers the notes about that thing in this workspace and in each workspace it
/// was promoted out of that the caller may view, each note marked with its workspace (FDW-8984). A source the caller may not view leaves its notes out and is not
/// said to exist.
/// <para>
/// The filters (<c>subjectKind</c>, <c>subjectId</c>, <c>kind</c>, <c>answered</c>) choose which notes the caller is reading. Replies are read with the note
/// they answer, whatever they match, so a question found by its answered state is never shown without its answers (FDW-8978).
/// </para>
/// </remarks>
public abstract class ListWorkspaceNotesEndpointBase : CrudGetEndpointBase<ListWorkspaceNotesRequest, WorkspaceNoteListResponse>
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly INoteConfigurationProvider _notes;
    private readonly WorkspaceNoteProjector _projector;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceNotesEndpointBase"/> class the way 1.8.0 did, from the data set provider that labelled a data set subject (FDW-9147).</summary>
    /// <remarks>Labels the two kinds 1.8.0 labelled, a data set and a workspace, and no other. A host that registers label sources of its own uses the constructor that takes <see cref="IWorkspaceSubjectLabels"/>.</remarks>
    protected ListWorkspaceNotesEndpointBase(
        ILogger<ListWorkspaceNotesEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        INoteConfigurationProvider notes,
        IUserConfigurationProvider users,
        IDataSetConfigurationProvider dataSets,
        IWorkspaceAccessPolicy access)
        : this(logger, workspaces, notes, users, ReleaseOneEightNoteSubjectLabels.Of(workspaces, dataSets), access)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceNotesEndpointBase"/> class.</summary>
    protected ListWorkspaceNotesEndpointBase(
        ILogger<ListWorkspaceNotesEndpointBase> logger,
        IWorkspaceConfigurationProvider workspaces,
        INoteConfigurationProvider notes,
        IUserConfigurationProvider users,
        IWorkspaceSubjectLabels labels,
        IWorkspaceAccessPolicy access) : base(logger)
    {
        _workspaces = workspaces;
        _notes = notes;
        _projector = new WorkspaceNoteProjector(users, labels, logger);
        _access = access;
    }

    /// <summary>Gets the resource name used for policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>Viewing a workspace is decided by <see cref="IWorkspaceAccessPolicy.MayView"/>, not by a platform permission alone (FDW-936).</remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override string Route => "/workspaces/{Name}/notes";

    /// <inheritdoc />
    protected override string EndpointSummary => "List a workspace's notes";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Returns the notes raised in this workspace, newest first, each with its replies. Narrow it with subjectKind and subjectId (both or neither), kind and answered. "
        + "With a subject stated it also answers the notes about that thing from the workspaces it was promoted out of, each marked with its workspace.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(ListWorkspaceNotesRequest request) => request.Name;

    /// <inheritdoc />
    /// <remarks>
    /// Split by what each step decides (FDW007): <see cref="Filters"/> refuses a filter that is sent and is not a value, <see cref="Visible"/> decides whether the
    /// caller may see the workspace, and this method reads the notes the filters select and projects them.
    /// </remarks>
    protected override async Task<IGenericResult<WorkspaceNoteListResponse?>> FindByIdentifier(
        ListWorkspaceNotesRequest request, CancellationToken ct)
    {
        var filters = Filters(request);
        if (filters.IsFailure) return filters.ToNewResult<WorkspaceNoteListResponse?>();
        if (filters.Value is not { } filter) return NoValue(request.Name);

        var visible = await Visible(request.Name, ct).ConfigureAwait(false);
        if (visible.IsFailure) return visible.ToNewResult<WorkspaceNoteListResponse?>();

        // Null is a real answer -- no workspace by that name, or one hidden from the caller -- and the base turns it into a 404.
        // A workspace with no notes is a different answer: an empty list.
        if (visible.Value is not { } workspace) return GenericResult<WorkspaceNoteListResponse?>.Success(null);

        // With a subject stated the notes are the ones about that thing in this workspace and in every workspace it was promoted out of that the caller may
        // view, each with the workspace it was raised in (FDW-8984); otherwise they are this workspace's own.
        var read = filter.About is { } discussed
            ? await Discussion(workspace, discussed.Kind, discussed.Id, request.Name, ct).ConfigureAwait(false)
            : await Raised(workspace, request.Name, ct).ConfigureAwait(false);
        if (read.IsFailure) return read.ToNewResult<WorkspaceNoteListResponse?>();
        if (read.Value is not { } notesRead) return NoValue(request.Name);

        var current = notesRead.Notes;
        IReadOnlyList<INoteImplementationConfiguration> selected = [.. current.Where(n => Matches(n, request, filter.Kind))];

        var threads = await _projector.Threads(notesRead.WorkspaceNames, current, selected, ct).ConfigureAwait(false);
        if (threads.IsFailure) return threads.ToNewResult<WorkspaceNoteListResponse?>();
        if (threads.Value is not { } items) return NoValue(request.Name);

        WorkspaceNoteLog.DiscussionRead(Logger, request.Name, selected.Count, current.Count, items.Count);
        return GenericResult<WorkspaceNoteListResponse?>.Success(new WorkspaceNoteListResponse { Items = items });
    }

    // The filters a request states. A filter that is sent and is not a value is refused, never ignored: an unknown kind that matched everything would answer
    // a different question. A subject is a kind and an id together: half of one is refused, and a whole one is checked against the kinds a workspace can
    // hold (FDW-8984).
    private IGenericResult<NoteFilters> Filters(ListWorkspaceNotesRequest request)
    {
        var kind = KindFilter(request);
        if (kind.IsFailure) return kind.ToNewResult<NoteFilters>();

        var stated = WorkspaceSubjectFilter.Stated(request.Name, request.SubjectKind, request.SubjectId, Logger);
        if (stated.IsFailure) return stated.ToNewResult<NoteFilters>();

        // Stated says a whole subject was sent (half of one was refused above), so the kind and the id are both present here.
        (string Kind, Guid Id)? about = stated.Value && request.SubjectKind is { } subjectKind && request.SubjectId is { } subjectId ? (subjectKind, subjectId) : null;
        if (about is { } whole)
        {
            var subject = WorkspaceNoteSubjects.Validate(request.Name, whole.Kind, Logger);
            if (subject.IsFailure) return subject.ToNewResult<NoteFilters>();
        }

        return GenericResult<NoteFilters>.Success(new NoteFilters(kind.Value, about));
    }

    // The kind filter: none when the request sends none, the named kind when it sends one, refused when the name is not a kind.
    private IGenericResult<IWorkspaceNoteKind?> KindFilter(ListWorkspaceNotesRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Kind))
            return GenericResult<IWorkspaceNoteKind?>.Success(null);

        var named = WorkspaceNoteRules.Kind(request.Name, request.Kind, Logger);
        if (named.IsFailure) return named.ToNewResult<IWorkspaceNoteKind?>();
        if (named.Value is null)
        {
            return GenericResult<IWorkspaceNoteKind?>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger, ResultDetails.Create("name", request.Name));
        }

        return GenericResult<IWorkspaceNoteKind?>.Success(named.Value);
    }

    // The workspace when the caller may see it; success with none when there is no workspace of that name or it is hidden from the caller (both a 404), and an
    // undetermined decision passed on.
    private async Task<IGenericResult<IWorkspaceImplementationConfiguration?>> Visible(string name, CancellationToken ct)
    {
        var workspace = await _workspaces.Get(name, ct).ConfigureAwait(false);
        if (workspace.IsFailure) return workspace.ToNewResult<IWorkspaceImplementationConfiguration?>();
        if (workspace.Value is null) return GenericResult<IWorkspaceImplementationConfiguration?>.Success(null);

        var permitted = await _access.MayView(workspace.Value, ct).ConfigureAwait(false);
        if (permitted.IsFailure)
        {
            return WorkspaceAccessRefusals.Hides(permitted)
                ? GenericResult<IWorkspaceImplementationConfiguration?>.Success(null)
                : permitted.ToNewResult<IWorkspaceImplementationConfiguration?>();
        }

        return GenericResult<IWorkspaceImplementationConfiguration?>.Success(workspace.Value);
    }

    // A read that succeeded with no value is a fault of the provider, reported as the notes route reports it.
    private IGenericResult<WorkspaceNoteListResponse?> NoValue(string name) =>
        GenericResult<WorkspaceNoteListResponse?>.Failure(WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger, ResultDetails.Create("name", name));

    private async Task<IGenericResult<NotesRead>> Raised(IWorkspaceImplementationConfiguration workspace, string name, CancellationToken ct)
    {
        var notes = await _notes.Get(ct).ConfigureAwait(false);
        if (notes.IsFailure) return notes.ToNewResult<NotesRead>();

        if (notes.Value is null)
        {
            return GenericResult<NotesRead>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger,
                ResultDetails.Create("name", name));
        }

        return GenericResult<NotesRead>.Success(new NotesRead(
            [.. notes.Value.Where(n => n.WorkspaceId == workspace.Id && n.IsCurrent && !n.IsDeleted)],
            new Dictionary<Guid, string> { [workspace.Id] = workspace.Name }));
    }

    private async Task<IGenericResult<NotesRead>> Discussion(
        IWorkspaceImplementationConfiguration workspace, string subjectKind, Guid subjectId, string name, CancellationToken ct)
    {
        var about = await Resolve<IWorkspaceDiscussionReader>().About(workspace, subjectKind, subjectId, ct).ConfigureAwait(false);
        if (about.IsFailure) return about.ToNewResult<NotesRead>();
        if (about.Value is not { } found) return NoValueRead(name);

        // Every note the reader found was raised in a workspace it names; one that states none is a fault of the reader, refused and never left out quietly.
        var workspaceNames = new Dictionary<Guid, string>();
        foreach (var note in found)
        {
            if (note.Note.WorkspaceId is not { } raisedIn) return NoValueRead(name);
            workspaceNames.TryAdd(raisedIn, note.WorkspaceName);
        }

        return GenericResult<NotesRead>.Success(new NotesRead([.. found.Select(note => note.Note)], workspaceNames));
    }

    private IGenericResult<NotesRead> NoValueRead(string name) =>
        GenericResult<NotesRead>.Failure(WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), Logger, ResultDetails.Create("name", name));

    // The filters a request states: the note kind, and the subject when a whole one is sent.
    private sealed record NoteFilters(IWorkspaceNoteKind? Kind, (string Kind, Guid Id)? About);

    // The notes a read can see and the name of each workspace they were raised in.
    private sealed record NotesRead(IReadOnlyList<INoteImplementationConfiguration> Notes, IReadOnlyDictionary<Guid, string> WorkspaceNames);

    // Each filter that was sent must hold; one that was not sent narrows nothing.
    private static bool Matches(INoteImplementationConfiguration note, ListWorkspaceNotesRequest request, IWorkspaceNoteKind? kind) =>
        (kind is null || string.Equals(note.NoteKind, kind.Name, StringComparison.Ordinal))
        && (string.IsNullOrWhiteSpace(request.SubjectKind) || string.Equals(note.SubjectType, request.SubjectKind, StringComparison.Ordinal))
        && (request.SubjectId is not { } subjectId || note.SubjectId == subjectId)
        && (request.Answered is not { } answered || note.IsAnswered == answered);
}
