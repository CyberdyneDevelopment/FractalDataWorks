using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>The label of a note's subject and what the label says (FDW-8978).</summary>
/// <param name="Label">The label; present only when <paramref name="State"/> is <c>Resolved</c>.</param>
/// <param name="State">Whether the label was found, the subject's kind states none, or the subject was not found.</param>
public sealed record WorkspaceSubjectLabel(string? Label, IWorkspaceSubjectLabelState State);
