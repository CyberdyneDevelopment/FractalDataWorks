using System;

namespace Fdw.Services.Workspaces;

/// <summary>A question raised in a workspace that nobody has answered yet (FDW-8984).</summary>
/// <param name="NoteId">The question note's Id.</param>
/// <param name="SubjectKind">The kind of thing the question is about, a <c>WorkspaceResourceKinds</c> name.</param>
/// <param name="SubjectId">The Id of the thing the question is about.</param>
/// <param name="Body">The question.</param>
/// <param name="AskedByUserId">Who asked it.</param>
public sealed record WorkspaceOpenQuestion(Guid NoteId, string SubjectKind, Guid SubjectId, string Body, Guid AskedByUserId);
