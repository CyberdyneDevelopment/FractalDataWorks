using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Projects a workspace's notes onto their wire shape: each thread with its replies, and each note's author and subject label (FDW-8978).</summary>
/// <remarks>
/// Shared by the endpoints that answer notes, so a note a client has just written and the same note a refresh reads are drawn by one piece of code.
/// </remarks>
public sealed class WorkspaceNoteProjector
{
    private readonly IUserConfigurationProvider _users;
    private readonly IWorkspaceSubjectLabels _labels;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteProjector"/> class.</summary>
    /// <param name="users">Resolves an author's display name.</param>
    /// <param name="labels">Resolves a subject's label from the package that owns its kind.</param>
    /// <param name="logger">The logger of the endpoint that projects, which writes the refusals.</param>
    public WorkspaceNoteProjector(IUserConfigurationProvider users, IWorkspaceSubjectLabels labels, ILogger? logger = null)
    {
        _users = users;
        _labels = labels;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Projects the selected notes as threads.</summary>
    /// <param name="workspaceNames">The name of each workspace a note was raised in, by workspace Id: one for a workspace's own notes, several for the notes about a promoted thing (FDW-8984).</param>
    /// <param name="current">Every current note the read can see, the source of each reply.</param>
    /// <param name="selected">The notes a read selected, a subset of <paramref name="current"/>.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>
    /// Success with the threads, newest first: a selected note is a thread's top unless the note it answers is selected too (it then stands under that note),
    /// and each note carries every current note that answers it. A failed read of a user or of a label source ends the read and is passed up unchanged: an
    /// unreadable user store is not an account that no longer resolves. A note that states no workspace, or one <paramref name="workspaceNames"/> does not name,
    /// and a read that succeeds with no value are refused (<c>WorkspaceLoadReturnedNoValue</c>), never projected with a name chosen here.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IList<WorkspaceNoteResponse>>> Threads(
        IReadOnlyDictionary<Guid, string> workspaceNames,
        IReadOnlyList<INoteImplementationConfiguration> current,
        IReadOnlyList<INoteImplementationConfiguration> selected,
        CancellationToken cancellationToken = default)
    {
        var selectedIds = selected.Select(note => note.Id).ToHashSet();
        var tops = selected
            .Where(note => note.ParentNoteId is not { } parent || !selectedIds.Contains(parent))
            .OrderByDescending(note => note.CreateDate)
            .ToList();
        var answers = current
            .Where(note => note.ParentNoteId is not null)
            .ToLookup(note => note.ParentNoteId.GetValueOrDefault());

        var shown = Descendants(tops, answers);

        // The workspace each shown note was raised in, by note: a note the read gave that states no workspace, or one the names do not cover, is a fault of the read.
        var raisedIn = new Dictionary<Guid, string>();
        foreach (var note in shown)
        {
            if (note.WorkspaceId is not { } workspaceId || !workspaceNames.TryGetValue(workspaceId, out var workspaceName))
                return NoValue<IList<WorkspaceNoteResponse>>($"note {note.Id}");

            raisedIn[note.Id] = workspaceName;
        }
        var authors = await AuthorNames(shown, cancellationToken).ConfigureAwait(false);
        if (!authors.HasSucceeded(out var authorsValue))
            return authors.PassUp<IList<WorkspaceNoteResponse>>();
        if (authorsValue is not { } authorNames)
            return NoValue<IList<WorkspaceNoteResponse>>("the note authors");

        // One read of each kind's label source for all the subjects the page shows, not one per subject.
        var labels = await _labels.Of(shown.Select(note => (Kind: note.SubjectType, Id: note.SubjectId)), cancellationToken).ConfigureAwait(false);
        if (!labels.HasSucceeded(out var labelsValue))
            return labels.PassUp<IList<WorkspaceNoteResponse>>();
        if (labelsValue is not { } subjectLabels)
            return NoValue<IList<WorkspaceNoteResponse>>("the subject labels");

        IList<WorkspaceNoteResponse> threads = [.. tops.Select(top => Respond(top, raisedIn, answers, authorNames, subjectLabels, new HashSet<Guid>()))];
        return Result<IList<WorkspaceNoteResponse>>.Succeeded(threads);
    }

    /// <summary>Projects one note, with the replies it has.</summary>
    /// <remarks>A note in an answer was chosen by the workspace it was raised in, so it always states one; a note that states none is not projected.</remarks>
    /// <param name="workspaceName">The workspace the note was raised in.</param>
    /// <param name="current">Every current note of the workspace.</param>
    /// <param name="note">The note.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>Success with the note; a failure from a label source, passed up unchanged.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WorkspaceNoteResponse>> One(
        string workspaceName, IReadOnlyList<INoteImplementationConfiguration> current, INoteImplementationConfiguration note, CancellationToken cancellationToken = default)
    {
        if (note.WorkspaceId is not { } workspaceId)
            return NoValue<WorkspaceNoteResponse>($"note {note.Id}");

        var projected = await Threads(new Dictionary<Guid, string> { [workspaceId] = workspaceName }, current, [note], cancellationToken).ConfigureAwait(false);
        if (!projected.HasSucceeded(out var projectedValue))
            return projected.PassUp<WorkspaceNoteResponse>();

        // The one note asked for is the one thread: an answer without it is a fault of the projection, never an empty response.
        return projectedValue is [var thread, ..]
            ? Result<WorkspaceNoteResponse>.Succeeded(thread)
            : NoValue<WorkspaceNoteResponse>(workspaceName);
    }

    [ReturnsResultCodes(90000)]
    private Result<T> NoValue<T>(string what) =>
        Failure.From(WorkspacesResultCodes.ByName("WorkspaceLoadReturnedNoValue"), _logger, ResultDetails.Create("name", what));

    private static List<INoteImplementationConfiguration> Descendants(
        IReadOnlyList<INoteImplementationConfiguration> tops, ILookup<Guid, INoteImplementationConfiguration> answers)
    {
        var seen = new HashSet<Guid>();
        var shown = new List<INoteImplementationConfiguration>();
        var pending = new Stack<INoteImplementationConfiguration>(tops);
        while (pending.Count > 0)
        {
            var note = pending.Pop();
            if (!seen.Add(note.Id))
                continue;

            shown.Add(note);
            foreach (var reply in answers[note.Id])
                pending.Push(reply);
        }

        return shown;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Dictionary<Guid, string?>>> AuthorNames(IReadOnlyList<INoteImplementationConfiguration> notes, CancellationToken cancellationToken)
    {
        // Resolved once per distinct author rather than once per note: a busy workspace is mostly one person's notes, and the same lookup repeated per row
        // is the shape that turns a list into N queries.
        var names = new Dictionary<Guid, string?>();
        foreach (var authorId in notes.Select(note => note.AuthorUserId).Distinct())
        {
            var user = await _users.Get(authorId, cancellationToken).ConfigureAwait(false);

            // A read that failed ends the read, as it is: an unreadable user store must not look like a departed account (FDW-8984 did the same for a promotion's sources).
            if (!user.HasSucceeded(out var userValue))
                return user.PassUp<Dictionary<Guid, string?>>();

            // Null, never empty. The client draws initials from this, so an empty string gives an empty avatar that reads as a rendering bug rather
            // than as a departed colleague; a read that succeeded and found no user, or one with no name, is the one case the note still shows, with no name.
            names[authorId] = userValue is { Name.Length: > 0 } found ? found.Name : null;
        }

        return Result<Dictionary<Guid, string?>>.Succeeded(names);
    }

    private static WorkspaceNoteResponse Respond(
        INoteImplementationConfiguration note,
        IReadOnlyDictionary<Guid, string> raisedIn,
        ILookup<Guid, INoteImplementationConfiguration> answers,
        IReadOnlyDictionary<Guid, string?> authors,
        IReadOnlyDictionary<(string Kind, Guid Id), WorkspaceSubjectLabel> labels,
        IReadOnlySet<Guid> ancestors)
    {
        // The notes above this one, so a hand-edited row that answers its own reply cannot make the projection recurse for ever.
        var branch = new HashSet<Guid>(ancestors) { note.Id };
        var label = labels[(note.SubjectType, note.SubjectId)];

        return new WorkspaceNoteResponse
        {
            Id = note.Id,
            WorkspaceName = raisedIn[note.Id],
            Body = note.Body,
            At = note.CreateDate,
            AuthorUserId = note.AuthorUserId,
            AuthorName = authors[note.AuthorUserId],
            SubjectKind = note.SubjectType,
            SubjectKey = note.SubjectId,
            SubjectLabel = label.Label,
            SubjectLabelState = label.State.Name,
            NoteKind = note.NoteKind,
            ParentNoteId = note.ParentNoteId,
            IsAnswered = note.IsAnswered,
            AnsweredByUserId = note.AnsweredByUserId,
            AnsweredAt = note.AnsweredAt,
            Replies = [.. answers[note.Id]
                .Where(reply => !branch.Contains(reply.Id))
                .OrderByDescending(reply => reply.CreateDate)
                .Select(reply => Respond(reply, raisedIn, answers, authors, labels, branch))],
        };
    }
}
