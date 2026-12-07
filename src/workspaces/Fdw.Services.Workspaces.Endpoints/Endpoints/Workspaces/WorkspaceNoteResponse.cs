using System;
using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A note raised inside a workspace.</summary>
/// <remarks>
/// A note has few fields by design. There is no title, no severity and no assignee: the moment a note has those it is a ticket, and people stop
/// writing them — which costs every observation that was never worth filing but was worth saying. What a note is, is its <see cref="NoteKind"/>: a
/// comment, a question (which is answered or not) or a reply (which answers a note, and carries no answered state of its own) (FDW-8978).
/// </remarks>
public class WorkspaceNoteResponse
{
    /// <summary>Gets or sets the note's identity.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name of the workspace the note was raised in.</summary>
    public string WorkspaceName { get; set; } = string.Empty;

    /// <summary>Gets or sets the text. The entire content of the note.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Gets or sets when it was written, from the server clock.</summary>
    public DateTimeOffset At { get; set; }

    /// <summary>Gets or sets the author's stable identity.</summary>
    public Guid AuthorUserId { get; set; }

    /// <summary>Gets or sets the author's display name, or null when the account no longer resolves.</summary>
    /// <remarks>
    /// Null and never empty. A client draws initials from this, so an empty string gives an empty
    /// avatar that reads as a rendering bug rather than as a departed colleague — the two have to
    /// stay distinguishable.
    /// </remarks>
    public string? AuthorName { get; set; }

    /// <summary>Gets or sets what kind of thing the note is about.</summary>
    public string SubjectKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject's identity within that kind.</summary>
    /// <remarks>
    /// A Guid, not a name: workspace.Note.SubjectId is a non-nullable uniqueidentifier, so the
    /// column cannot carry a name for any kind.
    /// </remarks>
    public Guid SubjectKey { get; set; }

    /// <summary>Gets or sets a human label for the subject, when this kind can be resolved cheaply.</summary>
    /// <remarks>
    /// PRESENT MEANS RESOLVED. Absent never claims the subject was deleted — only that nothing
    /// looked it up. Resolved for DataSet and Workspace, which are one lookup each; omitted for the
    /// kinds that would mean reaching into a further five domains from this endpoint.
    ///
    /// Deliberately not null-for-unresolvable: null would have to mean either "gone" or "not
    /// looked at", and a client cannot tell those apart. A real deletion signal, if one is ever
    /// wanted, is its own field rather than an overload of this one.
    /// </remarks>
    public string? SubjectLabel { get; set; }

    /// <summary>Gets or sets why the label is present or absent: <c>Resolved</c>, <c>KindStatesNoLabel</c> or <c>SubjectNotFound</c> (FDW-8978).</summary>
    /// <remarks>Replaces the old reading of an absent label, which could not say whether nothing looked or nothing was found.</remarks>
    public string SubjectLabelState { get; set; } = string.Empty;

    /// <summary>Gets or sets what the note is: the name of a <c>WorkspaceNoteKinds</c> option (FDW-8978).</summary>
    public string NoteKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the note this one answers, or null for a note that answers none.</summary>
    public Guid? ParentNoteId { get; set; }

    /// <summary>Gets or sets whether a question has been marked answered; false for every kind that cannot be.</summary>
    public bool IsAnswered { get; set; }

    /// <summary>Gets or sets the user who marked the note answered, or null until someone has.</summary>
    public Guid? AnsweredByUserId { get; set; }

    /// <summary>Gets or sets when the note was marked answered, or null until it is.</summary>
    public DateTimeOffset? AnsweredAt { get; set; }

    /// <summary>Gets or sets the notes that answer this one, newest first, each with its own replies.</summary>
    public IList<WorkspaceNoteResponse> Replies { get; set; } = [];
}
