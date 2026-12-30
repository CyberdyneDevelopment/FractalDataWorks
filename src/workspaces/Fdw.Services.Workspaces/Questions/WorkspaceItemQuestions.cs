using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces;

/// <summary>The questions the access policy answers about the items of one type in a workspace: view, read, add and manage.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(WorkspaceItemQuestionBase), typeof(IWorkspaceItemQuestion), typeof(WorkspaceItemQuestions))]
public abstract partial class WorkspaceItemQuestions : TypeCollectionBase<WorkspaceItemQuestionBase, IWorkspaceItemQuestion>
{
}
