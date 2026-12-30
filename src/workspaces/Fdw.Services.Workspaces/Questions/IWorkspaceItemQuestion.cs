using Fdw.Collections;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>A question the access policy answers about the items of one type in a workspace.</summary>
public interface IWorkspaceItemQuestion : ITypeOption<int, WorkspaceItemQuestionBase>
{
    /// <summary>Gets why the answer was no, for the refusal's details.</summary>
    string Reason { get; }

    /// <summary>Whether the caller's rights on the items answer this question yes.</summary>
    /// <param name="rights">The caller's rights on the items of the type.</param>
    /// <returns><c>true</c> when the question is granted.</returns>
    bool Grants(WorkspaceItemRights rights);

    /// <summary>The refusal code to answer with when this question is refused.</summary>
    /// <param name="views">Whether the caller may view the workspace, that is whether they have it at all.</param>
    /// <returns>A <c>WorkspacesResultCodes</c> name.</returns>
    string RefusalCode(bool views);
}
