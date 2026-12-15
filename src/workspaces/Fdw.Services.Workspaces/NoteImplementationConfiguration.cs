using System;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Maps to <c>workspace.Note</c> — an observation someone leaves on a resource.
/// </summary>
/// <remarks>
/// <para>
/// A note is not an annotation. <c>catalog.DataSetAnnotation</c> is the durable description of a
/// data set — business owner, classification, update frequency — and stays where it is. A note is
/// what somebody thought while looking at something.
/// </para>
/// <para>
/// Why there is no title: a note has a body, a subject and a kind, and no assignee. A note is a comment, a question or a reply
/// (<see cref="WorkspaceNoteKinds"/>, FDW-8978): a question is marked answered, a reply names the note it answers. This replaces the two unwired
/// note tables rather than joining them.
/// </para>
/// <para>
/// Why <see cref="SubjectType"/> admits a snapshot: the place people most want to leave a note is
/// a value, and a cell reference is not stable — the same query answers differently tomorrow, so
/// a note pinned to one decays into a comment about nothing. Noting a value captures a snapshot
/// first and notes the capture, which carries its own verdict and trace hash.
/// </para>
/// </remarks>
[GenerateMapper]
public sealed partial class NoteImplementationConfiguration
    : INoteImplementationConfiguration
{
    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Implementation { get; set; } = string.Empty;


    /// <summary>Gets or sets the durable logical identity.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the row name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the kind of thing this note is about.</summary>
    public string SubjectType { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject's logical identity.</summary>
    public Guid SubjectId { get; set; }

    /// <summary>
    /// Gets or sets the workspace the note was raised in, when there is one. A note may be left on
    /// a shared resource outside any project.
    /// </summary>
    public Guid? WorkspaceId { get; set; }

    /// <summary>Gets or sets the note text.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Gets or sets who wrote it.</summary>
    public Guid AuthorUserId { get; set; }

    /// <summary>Gets or sets the name of the <see cref="WorkspaceNoteKinds"/> option: what this note is (FDW-8978).</summary>
    public string NoteKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the note this one answers; set only for a kind that needs a parent, and then a current note of the same workspace and subject (FDW-8978).</summary>
    public Guid? ParentNoteId { get; set; }

    /// <summary>Gets or sets whether a question has been marked answered; stated by whoever writes the note, and false for a kind that cannot be answered (FDW-8978).</summary>
    public bool IsAnswered { get; set; }

    /// <summary>Gets or sets the user who marked the note answered; null until it is (FDW-8978).</summary>
    public Guid? AnsweredByUserId { get; set; }

    /// <summary>Gets or sets when the note was marked answered; null until it is (FDW-8978).</summary>
    public DateTimeOffset? AnsweredAt { get; set; }

    /// <summary>Gets or sets the optional tenant scope.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Gets or sets the optional row-level visibility group.</summary>
    public Guid? VisibilityGroupId { get; set; }

    /// <summary>Gets or sets whether this is the current active version of the row.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether the row has been soft-deleted.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Gets or sets the original creation date from the source system.</summary>
    public DateTimeOffset? SrcCreateDate { get; set; }

    /// <summary>Gets or sets the timestamp when the row was created.</summary>
    public DateTimeOffset CreateDate { get; set; }

    /// <summary>Gets or sets the database user who created the row.</summary>
    public string CreateBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the row was created.</summary>
    public string CreateOnBehalfOf { get; set; } = string.Empty;

    /// <summary>Gets or sets the timestamp when the row was last modified.</summary>
    public DateTimeOffset ModifyDate { get; set; }

    /// <summary>Gets or sets the database user who last modified the row.</summary>
    public string ModifyBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the row was last modified.</summary>
    public string ModifyOnBehalfOf { get; set; } = string.Empty;
}
