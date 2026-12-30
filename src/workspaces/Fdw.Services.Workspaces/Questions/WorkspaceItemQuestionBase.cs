using Fdw.Collections;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Base for a question the access policy answers about the items of one type in a workspace.</summary>
public abstract class WorkspaceItemQuestionBase : TypeOptionBase<WorkspaceItemQuestionBase>, IWorkspaceItemQuestion
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemQuestionBase"/> class.</summary>
    /// <param name="name">The question's name.</param>
    /// <param name="reason">Why the answer was no, for the refusal's details.</param>
    protected WorkspaceItemQuestionBase(string name, string reason) : base(name)
    {
        Reason = reason;
    }

    /// <inheritdoc />
    public string Reason { get; }

    /// <inheritdoc />
    public abstract bool Grants(WorkspaceItemRights rights);

    /// <inheritdoc />
    public abstract string RefusalCode(bool views);
}
